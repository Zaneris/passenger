using Avalonia.Controls;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The front a stop takes and Continue gives back: where the window came forward for a stop over the program debugged,
/// that program's window is there again once the person's Resume Program runs it on, or the browser's Passenger opened its
/// page in. Any other program's window that was in front stays behind the code. The front stays, too, where the person has
/// been anywhere else since, where Passenger no longer has it, at a step, and at an agent's or a program's own going on.</summary>
public partial class MainWindow
{
    /// <summary>How long a program runs on before it is given the front, so one that stops again at once (a breakpoint in a
    /// loop) doesn't have the windows change places at every press.</summary>
    private static readonly TimeSpan FrontGivenAfter = TimeSpan.FromMilliseconds(300);

    /// <summary>The window in front before a stop called Passenger there, until it is given the front or the person leaves
    /// Passenger by themselves.</summary>
    private FrontWindow? frontTaken;

    private Debounce? givingFront;

    /// <summary>How often the front is looked at while the system keeps Passenger behind at a stop.</summary>
    private static readonly TimeSpan FrontLookedAtEvery = TimeSpan.FromMilliseconds(250);

    private Debounce? lookingAtFront;

    /// <summary>The looks in a row that found the person in another program than the front was taken from.</summary>
    private int elsewhere;

    /// <summary>The session the person's Resume Program last set going, and its stops until then.</summary>
    private (DebugSession Session, int Stops)? wentOn;

    /// <summary>How the window in front is told, where it is another program's: the system's, or a test's.</summary>
    public Func<Window, FrontWindow?> InFront { get; set; } = FrontWindow.Theirs;

    /// <summary>Called in front by a stop: what stands there now is kept, a stop Passenger is in front at already (a step's)
    /// leaving what an earlier one kept.</summary>
    private void KeepFront()
    {
        frontTaken = InFront(this) ?? frontTaken;
        elsewhere = 0;
        if (frontTaken is not null)
        {
            lookingAtFront ??= new Debounce(FrontLookedAtEvery, LookAtFront, unheld: "it looks for as long as the person leaves Passenger behind, which is no work to wait out");
            lookingAtFront.Restart();
        }
    }

    /// <summary>Looks at who is in front until Passenger is: a system that keeps it behind at a stop (GNOME, Windows where the
    /// person types elsewhere) never tells it that it was left, so a person who went to another program is found here. Twice
    /// in a row, as the way to Passenger itself leads over the taskbar.</summary>
    private Task LookAtFront()
    {
        FrontWindow? now = InFront(this);
        if (frontTaken is not { } taken || !IsVisible || (now is null && OwnWindowActive()))
        {
            return Task.CompletedTask;
        }
        if (now?.Process == taken.Process)
        {
            // Of the program's windows, the one the person was in last.
            (frontTaken, elsewhere) = (now, 0);
        }
        else if (++elsewhere == 2)
        {
            frontTaken = null;
            return Task.CompletedTask;
        }
        lookingAtFront?.Restart();
        return Task.CompletedTask;
    }

    /// <summary>The person's Resume Program let a program run on: the front is given back once it has run a moment.</summary>
    private void GiveFrontBack(DebugSession session)
    {
        if (frontTaken is null)
        {
            return;
        }
        wentOn = (session, session.Stops);
        givingFront ??= new Debounce(FrontGivenAfter, async () =>
        {
            if (wentOn is not { } on || !RunsOn(on) || frontTaken is not { } theirs)
            {
                return;
            }
            bool its = await IsOfRunAsync(on.Session, theirs.Process);
            if (frontTaken != theirs || !RunsOn(on))
            {
                return;
            }
            frontTaken = null;
            if (its)
            {
                theirs.GiveBack();
            }
        });
        givingFront.Restart();
    }

    /// <summary>Whether a program runs on since the person's Resume Program, Passenger still in front.</summary>
    private bool RunsOn((DebugSession Session, int Stops) on) => on.Session.State == DebugState.Running && on.Session.Stops == on.Stops && OwnWindowActive();

    /// <summary>Whether a window's process is of a session's run: a program debugged in it here, one such a program started, or the
    /// browser Passenger opened a page of the run in.</summary>
    private async Task<bool> IsOfRunAsync(DebugSession debugged, int process)
    {
        IReadOnlyList<ToolWindows.DebugTab> run = session.Debug.RunOf(debugged);
        List<int> programs = [];
        foreach (DebugSession each in run.Select(tab => tab.Session).OfType<DebugSession>().Where(each => each.IsLocal && each.ProcessStarted.IsCompletedSuccessfully))
        {
            programs.Add(await each.ProcessStarted);
        }
        if (await BackgroundWork.Run(() => programs.Any(program => DotnetProcesses.IsOf(process, program))))
        {
            return true;
        }
        foreach (Run.LaunchPlan plan in run.Select(tab => tab.Plan).OfType<Run.LaunchPlan>())
        {
            if (Run.BrowserLaunch.Address(plan.BrowserUrl) is { } page && browsed.Contains(page)
                && await Run.PageBrowsers.IsAsync(process, Run.PageBrowsers.Of(plan.BrowserLine, plan.Name, settings.Browser)))
            {
                return true;
            }
        }
        return false;
    }
}
