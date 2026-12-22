using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>What a screenshot's <c>--wait-for</c> waits on, the window running meanwhile: a debugged program's next stop
/// (<see cref="Awaited.Paused"/>), the window drawn alike for a while (<see cref="Awaited.Still"/>), or what an
/// <see cref="AwaitedElement"/> names (<see cref="Awaited.Shown"/>). One that never comes within the limit ends the run, the
/// picture of the window as it stands then kept to say why.</summary>
[VerbatimWords("the headless screenshot run's words on standard error, which agents and tests drive and read in English")]
internal sealed class ScreenshotWaits(MainWindow window, Func<bool> settle)
{
    /// <summary>How long what is waited for may take: a build and an AppHost's start on a busy machine among them.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    /// <summary>How long the window draws nothing new to be still, longer than the pause between two answers of what it asks.</summary>
    private static readonly TimeSpan Stillness = TimeSpan.FromMilliseconds(400);

    private static readonly TimeSpan Between = TimeSpan.FromMilliseconds(50);

    /// <summary>The stop the last wait for one took, which the next goes past.</summary>
    private (DebugSession Session, int Stop)? stop;

    /// <summary>Runs the window until what the step names has come.</summary>
    public void Until(ScriptStep.WaitFor step)
    {
        Deadline limit = Deadline.In(Waits.Of(Limit));
        Func<bool> come = step.For switch
        {
            Awaited.Paused => Stopped,
            Awaited.Still => Still(),
            _ => () => Shows(step.Element!, limit) != step.Element!.None,
        };
        while (!come())
        {
            if (limit.Passed)
            {
                string never = step.For switch
                {
                    Awaited.Paused => "no debugged program came to a stop",
                    Awaited.Still => "the window never stood still",
                    _ => step.Element!.None ? "Passenger's windows went on showing one" : "nothing in Passenger's windows shows it",
                };
                throw new NeverCame($"--wait-for {step.Text}: {never} within {Durations.Said(Waits.Of(Limit))}");
            }
            Screenshot.Pump(Between);
        }
    }

    /// <summary>Whether a debugged program is paused at a stop no wait took before, read as far as it will be, which this one takes.</summary>
    private bool Stopped()
    {
        DebugController debugger = window.Session.Debug;
        DebugSession? paused = debugger.Tabs.Select(t => t.Session)
            .FirstOrDefault(s => s is { State: DebugState.Paused } && stop != (s, s.Stops) && debugger.HasRead(s));
        if (paused is null)
        {
            return false;
        }
        stop = (paused, paused.Stops);
        return true;
    }

    /// <summary>Whether the window in front has drawn alike, nothing under way, for as long as <see cref="Stillness"/>.</summary>
    private Func<bool> Still()
    {
        byte[] before = [], now = [];
        Deadline still = Deadline.In(Stillness);
        return () =>
        {
            bool settled = settle();
            using WriteableBitmap? frame = window.Frontmost.CaptureRenderedFrame();
            if (frame is null)
            {
                return false;
            }
            using ILockedFramebuffer drawn = frame.Lock();
            Array.Resize(ref now, drawn.RowBytes * drawn.Size.Height);
            Marshal.Copy(drawn.Address, now, 0, now.Length);
            bool alike = settled && now.AsSpan().SequenceEqual(before);
            (before, now) = (now, before);
            if (!alike)
            {
                still = Deadline.In(Stillness);
            }
            return alike && still.Passed;
        };
    }

    /// <summary>Whether an element the query finds shows in one of Passenger's windows, its property where one is named come to its
    /// number, or, for words alone, an editor shows them in its code or beside it.</summary>
    private bool Shows(AwaitedElement awaited, Deadline limit)
    {
        if (awaited.Property is null && AppQuery.WordsOf(awaited.Query) is { } words && EditorShows(words))
        {
            return true;
        }
        LiveApp own = LiveApp.Own();
        while (own.State == LiveAppState.Waiting && !limit.Passed)
        {
            Screenshot.Pump(Between);
        }
        Task<Inspector.AppTree> asked = own.AgentTreeAsync(awaited.Property is { } property ? [property] : []);
        while (!asked.IsCompleted && !limit.Passed)
        {
            Screenshot.Pump(TimeSpan.FromMilliseconds(5));
        }
        if (!asked.IsCompletedSuccessfully)
        {
            // What could not be read is not there yet, nor known to have gone.
            UnawaitedWork.Observe(asked);
            return awaited.None;
        }
        return AppQuery.Found(AppQuery.Flatten(asked.Result), awaited.Query).Any(n => n.Shows && n.Element.OutOfView != true && Reaches(n.Element, awaited));
    }

    private static bool Reaches(Inspector.Element element, AwaitedElement awaited) => awaited.Property is not { } property
        || (element.Values?.TryGetValue(property, out string? value) == true && double.TryParse(value, CultureInfo.InvariantCulture, out double held) && held >= awaited.Least);

    private bool EditorShows(string words) => window.Frontmost.GetVisualDescendants().OfType<CodeEditor>().Where(e => e.IsEffectivelyVisible)
        .Any(e => e.Decorations.LineAnnotations.Any(a => a.Text.Shown.Contains(words, StringComparison.Ordinal)) || e.Document.Snapshot.ToString().Contains(words, StringComparison.Ordinal));

    /// <summary>What a <c>--wait-for</c> named never came, which ends the run with the window as it stood pictured.</summary>
    internal sealed class NeverCame(string message) : Exception(message);
}
