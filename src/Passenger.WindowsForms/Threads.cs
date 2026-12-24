using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Passenger.WindowsForms;

/// <summary>A thread's apartment, which COM on Windows wants of one with windows and .NET refuses to set anywhere else: elsewhere a
/// thread is said to be of the one it was asked to be.</summary>
[DebuggerNonUserCode]
public static class Threads
{
    private static readonly ConditionalWeakTable<Thread, object> Asked = [];

    /// <summary>The thread the app's Main runs on, of one apartment as Windows Forms' template marks it.</summary>
    internal static Thread? Main { get; set; }

    [InsteadOf(typeof(Thread), nameof(Thread.SetApartmentState))]
    public static void SetApartmentState(Thread thread, ApartmentState state)
    {
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(state);
            return;
        }
        Asked.AddOrUpdate(thread, state);
    }

    [InsteadOf(typeof(Thread), nameof(Thread.TrySetApartmentState))]
    public static bool TrySetApartmentState(Thread thread, ApartmentState state)
    {
        if (OperatingSystem.IsWindows())
        {
            return thread.TrySetApartmentState(state);
        }
        Asked.AddOrUpdate(thread, state);
        return true;
    }

    [InsteadOf(typeof(Thread), nameof(Thread.GetApartmentState))]
    public static ApartmentState GetApartmentState(Thread thread) =>
        OperatingSystem.IsWindows() ? thread.GetApartmentState() : Asked.TryGetValue(thread, out object? state) ? (ApartmentState)state : thread == Main ? ApartmentState.STA : ApartmentState.MTA;
}
