using System.Diagnostics;
using System.Runtime.CompilerServices;
using ThreadState = System.Threading.ThreadState;

namespace Passenger.WindowsForms;

/// <summary>A thread's apartment, which COM on Windows wants of one with windows and .NET refuses to set anywhere else: elsewhere a
/// thread is said to be of the one it was asked to be. And its start: where the main thread serves the windows it does so until the
/// last thread that may open one has ended, and .NET tells nobody which there are.</summary>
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

    [InsteadOf(typeof(Thread), nameof(Thread.Start))]
    public static void Start(Thread thread)
    {
        thread.Start();
        Remember(thread);
    }

    [InsteadOf(typeof(Thread), nameof(Thread.Start))]
    public static void Start(Thread thread, object? given)
    {
        thread.Start(given);
        Remember(thread);
    }

    [InsteadOf(typeof(Thread), nameof(Thread.UnsafeStart))]
    public static void UnsafeStart(Thread thread)
    {
        thread.UnsafeStart();
        Remember(thread);
    }

    [InsteadOf(typeof(Thread), nameof(Thread.UnsafeStart))]
    public static void UnsafeStart(Thread thread, object? given)
    {
        thread.UnsafeStart(given);
        Remember(thread);
    }

    /// <summary>Known once started: until then the one that starts it holds the windows itself.</summary>
    private static void Remember(Thread thread)
    {
        if (AppContext.GetData(App.StartedData) is List<Thread> started)
        {
            lock (started)
            {
                started.RemoveAll(each => (each.ThreadState & ThreadState.Stopped) != 0);
                started.Add(thread);
            }
        }
    }

    [InsteadOf(typeof(Thread), nameof(Thread.GetApartmentState))]
    public static ApartmentState GetApartmentState(Thread thread) =>
        OperatingSystem.IsWindows() ? thread.GetApartmentState() : Asked.TryGetValue(thread, out object? state) ? (ApartmentState)state : thread == Main ? ApartmentState.STA : ApartmentState.MTA;
}
