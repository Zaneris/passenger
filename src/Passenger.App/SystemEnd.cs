using System.Diagnostics;
using System.Runtime.InteropServices;
using Passenger.App.Run.Devices;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The system's request to end the process (SIGTERM on macOS and Linux: a session ending, a plain kill, an agent's
/// client that closed the input just before), taken as an end of the process's own, so what it keeps is written and what it
/// started ends, where .NET would end it at once, running nothing of it. Windows ends a session through its windows.</summary>
public static class SystemEnd
{
    /// <summary>How long the process has to end, once asked, before it goes however far it got: under the 5 s GNOME gives an
    /// app before it kills it.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    /// <summary>How long before <see cref="Limit"/> the process stops waiting for what it started, so it goes by its own end.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(0.5);

    private static PosixSignalRegistration? windows;
    private static long askedAt;

    /// <summary>Whether the system asked the process to end: its windows close asking the person nothing, as nobody may be
    /// there to answer in the time given.</summary>
    public static bool Asked { get; private set; }

    /// <summary>Whether the system may end the session by a close of the windows as an app's own quit closes them, as Windows
    /// ends one as its person signs out, where its shutdown and every other system say what they are.</summary>
    public static bool SignsOutAsQuit { get; set; } = OperatingSystem.IsWindows();

    /// <summary>Whether a window's close is the system's, ending the session or Passenger: nobody may be there to answer.</summary>
    internal static bool Ends(Avalonia.Controls.WindowClosingEventArgs closing) => Asked || closing.CloseReason == Avalonia.Controls.WindowCloseReason.OSShutdown
        || SignsOutAsQuit && closing is { CloseReason: Avalonia.Controls.WindowCloseReason.ApplicationShutdown, IsProgrammatic: false };

    private static bool sessionEnds;

    /// <summary>Whether the system ends Passenger, asked by its signal or as its session ends, by how the last window closed: what
    /// Passenger would begin as it ends, an update's install above all, would be cut short, and is left for the next start.</summary>
    public static bool Ending => Asked || sessionEnds;

    /// <summary>A window closes, by the system or not: the last to close says which for Passenger, as a session's end that another
    /// window held up may have been called off.</summary>
    internal static void Closing(Avalonia.Controls.WindowClosingEventArgs closing) => sessionEnds = Ends(closing);

    /// <summary>Ends as <paramref name="ending"/>, what the process started, has ended, or once the time to wait for it is up,
    /// when the process's own exit ends what is left of it; an app's end on a device, which that would not, has its own.</summary>
    internal static Task EndedInTime(Task ending)
    {
        TimeSpan left = Limit - Margin - Stopwatch.GetElapsedTime(askedAt);
        return Task.WhenAll(ending.EndedWithin(left > TimeSpan.Zero ? left : TimeSpan.Zero), DeviceStart.EveryOut().EndedWithin(DeviceLaunches.EndLimit));
    }

    /// <summary>Has the system's request end the process as <paramref name="end"/> does, on the signal's own thread, the
    /// process going after <see cref="Limit"/> at the latest, or once what its starts put on devices is out (<see
    /// cref="ExitOnceEndedAsync"/>), unless <paramref name="kept"/> takes the request as its own. Null where the system has
    /// no such signal.</summary>
    internal static PosixSignalRegistration? Take(Action end, Func<bool>? kept = null)
    {
        try
        {
            return PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                if (kept?.Invoke() == true)
                {
                    return;
                }
                askedAt = Stopwatch.GetTimestamp();
                Asked = true;
                end();
                IdeErrors.Observe(ExitOnceEndedAsync());
            });
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Has the system's request close the person's windows (<see cref="CloseWindows"/>), then go on as <paramref
    /// name="closed"/> does where their closing does not end the process, for as long as it lives. UI thread only, before the
    /// first window opens: one asked to end by the signal itself would leave the window's socket and what it keeps.</summary>
    internal static void TakeForWindows(Action? closed = null)
    {
        UiThread.Check();
        windows ??= Take(() => UiThread.Post(() =>
        {
            CloseWindows();
            closed?.Invoke();
        }));
    }

    /// <summary>Every window closed as Passenger's quit closes it, its files saved and its solution kept for the next start,
    /// the person asked nothing.</summary>
    public static void CloseWindows()
    {
        Asked = true;
        IdeErrors.Write("The system asked Passenger to end: its windows close, asking nothing");
        PassengerApp.Quit();
    }

    /// <summary>The request taken back, for a test whose process outlives the windows it closed.</summary>
    public static void Forget() => Asked = sessionEnds = false;

    /// <summary>The process gone, however far its end got, <see cref="Limit"/> after the system asked it to end, its state's
    /// changes written first, or later while an app's end on a device is under way: once every start there is out, within
    /// the <see cref="DeviceLaunches.EndLimit"/> a folder's end gives them, as an end through its input waits for them.</summary>
    private static async Task ExitOnceEndedAsync()
    {
        try
        {
            await Task.WhenAll(Task.Delay(Limit), DeviceStart.EveryOut().WaitAsync(DeviceLaunches.EndLimit));
        }
        catch (TimeoutException)
        {
            // Past that limit the process goes all the same.
        }
        State.StateStore.LandWaiting();
        Environment.Exit(143);
    }
}
