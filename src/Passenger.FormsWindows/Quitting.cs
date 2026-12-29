using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Passenger.Editor;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>The program is to end, by the person or by their system. Nobody who listens is taken for a yes: macOS, a Linux desktop and .NET would each end it at once, with what the person
/// hasn't saved and no question of the program's. A Mac's Quit asks its windows to close as their own buttons do (UserClosing); the end of the session asks as Windows does then.</summary>
internal static class Quitting
{
    /// <summary>How long the system is let wait for a word of a program that saves, say. macOS waits 45 seconds before it gives up a sign-out; GNOME names a program that says nothing for
    /// one second, and goes on after ten. The windows' thread is held for that, so once the program has a question to the person, which can't be drawn meanwhile, the word is no: the
    /// session stays until the program has ended by itself.</summary>
    private static readonly TimeSpan ToSay = TimeSpan.FromSeconds(OperatingSystem.IsMacOS() ? 40 : 3);

    /// <summary>How long a program whose windows are gone has for the rest: what its Main does after them, and threads it leaves behind, which on Windows run on unseen for good.</summary>
    internal static TimeSpan ToEnd { get; set; } = TimeSpan.FromSeconds(30);

    private static PosixSignalRegistration? terminates;

    private static Task Returned => AppContext.GetData(WindowsForms.App.ReturnsData) as Task ?? Task.CompletedTask;

    /// <summary>The window that was asked to close last, until it is gone or the person goes on in it; 0 for none.</summary>
    private static nint asked;

    /// <summary>Hears of it from now on, once the platform is there.</summary>
    public static void Listen()
    {
        terminates ??= PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal =>
        {
            const int Terminated = 143;
            signal.Cancel = true;
            Unawaited.Observe(EndAsync(Terminated));
        });
        PlatformServices.Stand(typeof(IPlatformLifetimeEventsImpl), platform =>
        {
            // Avalonia's view is there by now.
            MacQuit.KeysFirst();
            // A Linux desktop's session manager asks at the end of a session alone.
            ((IPlatformLifetimeEventsImpl)platform).ShutdownRequested += (_, asks) => asks.Cancel = OperatingSystem.IsLinux() || MacQuit.IsSession() ? !Agrees() : Quit();
            return null;
        });
    }

    /// <summary>Ends the program once all its windows agree.</summary>
    private static async Task EndAsync(int code)
    {
        if (await SessionEnd.AskAsync(() => Ends(code)).ConfigureAwait(false))
        {
            Desk.EndLoops();
            await EndsAsync(code).ConfigureAwait(false);
        }
    }

    /// <summary>From now on the program ends, whatever it goes on to, and by this code where it says none.</summary>
    private static void Ends(int code) => (Environment.ExitCode, Desk.IsEnding) = (code, true);

    /// <summary>The program ends by itself as its Main returns; only one that doesn't is ended.</summary>
    private static async Task EndsAsync(int code)
    {
        await Task.Delay(ToEnd).ConfigureAwait(false);
        Environment.Exit(code);
    }

    /// <summary>Whether the session may end now. The program ends by itself in any case, once its windows agree.</summary>
    private static bool Agrees()
    {
        using ManualResetEventSlim said = new();
        bool may = false;
        Unawaited.Observe(AskedAsync());
        return said.Wait(ToSay) && may;

        async Task AskedAsync()
        {
            may = await SessionEnd.AskAsync(() => Ends(0), Said).ConfigureAwait(false);
            if (may)
            {
                // By a yes the system may end the program at once, so Main is done first.
                Desk.EndLoops();
                await Task.WhenAny(Returned, Task.Delay(ToSay)).ConfigureAwait(false);
            }
            Said();
            if (may)
            {
                // The system has its word first.
                Dispatcher.UIThread.Post(() => Unawaited.Observe(EndsAsync(0)), DispatcherPriority.Background);
            }
        }

        void Said()
        {
            try
            {
                said.Set();
            }
            catch (ObjectDisposedException)
            {
                // Nobody waits any more.
            }
        }
    }

    /// <summary>The person quits: the windows are asked one after another, each once the one before is gone, and the first that stays keeps the program. Always so that whoever asked is
    /// told no: the program ends by itself, with all it does after its last window.</summary>
    public static bool Quit()
    {
        asked = 0;
        AskNext();
        return true;
    }

    private static void AskNext()
    {
        if (Next() is { } next)
        {
            asked = next;
            Heard.CloseAsked(asked);
            return;
        }
        asked = 0;
        Unawaited.Observe(LastAsync());
    }

    private static nint? Next() => ((AvaloniaWindows)WindowSystem.It!).Forms.Where(form => form.IsShown && form is { IsQuiet: false, IsOwned: false }).MinBy(form => form.Handle)?.Handle;

    /// <summary>The last window is gone. After one closed for good Main goes on, as after its own close button: to its end, or to another window, by which the program stays. One that
    /// waits for messages with nothing to show has an icon left, say, and is asked as at the end of a session, which is all that is left to end it by.</summary>
    private static async Task LastAsync()
    {
        const int Looks = 50;
        long began = Stopwatch.GetTimestamp();
        bool wasAsked = false;
        for (; Stopwatch.GetElapsedTime(began) < ToEnd; await Task.Delay(Looks))
        {
            if (Next() is not null)
            {
                return;
            }
            if (!wasAsked && Desk.IsAtRest)
            {
                wasAsked = true;
                if (!await SessionEnd.AskAsync(null))
                {
                    return;
                }
                Desk.EndLoops();
            }
        }
        Environment.Exit(0);
    }

    /// <summary>A window is gone, or hides itself.</summary>
    public static void Gone(nint window)
    {
        if (window == asked)
        {
            AskNext();
        }
    }

    /// <summary>The person goes on in a window: it stayed.</summary>
    public static void Stays(nint window) => asked = window == asked ? 0 : asked;
}
