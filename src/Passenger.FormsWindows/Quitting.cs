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
    /// <summary>How long macOS and a session manager wait for a word of a program that saves, say. The windows' thread is held for that, so once the program has a question to the person,
    /// which can't be drawn meanwhile, the word is no: the session stays until the program has ended by itself.</summary>
    private static readonly TimeSpan ToSay = TimeSpan.FromSeconds(3);

    private static PosixSignalRegistration? terminates;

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
        if (await SessionEnd.AskAsync().ConfigureAwait(false))
        {
            Environment.Exit(code);
        }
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
            may = await SessionEnd.AskAsync(asks: Said).ConfigureAwait(false);
            Said();
            if (may)
            {
                // The system has its word first.
                Dispatcher.UIThread.Post(() => Environment.Exit(0), DispatcherPriority.Background);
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
        if (((AvaloniaWindows)WindowSystem.It!).Forms.Where(form => form.IsShown && form is { IsQuiet: false, IsOwned: false }).MinBy(form => form.Handle) is { } next)
        {
            asked = next.Handle;
            Heard.CloseAsked(asked);
            return;
        }
        // One that has no window any more, but an icon, say: it is asked as at the end of a session, which is all that is left to end it by.
        asked = 0;
        Unawaited.Observe(EndAsync(0));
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
