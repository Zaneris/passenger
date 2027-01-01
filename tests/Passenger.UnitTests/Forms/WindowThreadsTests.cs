using System.Diagnostics;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A window of a Windows Forms program as other threads than its own ask things of it, and a thread's timers beside one another.</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class WindowThreadsTests
{
    private const uint Popup = 0x80000000, Visible = 0x10000000;
    private const char Untouched = '#';

    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(20);

    [Fact]
    public void What_other_threads_ask_of_a_window_harms_neither() => Cases.All(
        ("A call its caller gave up never runs on what is the caller's again", A_call_its_caller_gave_up_never_runs_on_what_is_the_callers_again),
        ("A call that runs already is waited for, however long it takes", A_call_that_runs_already_is_waited_for_however_long_it_takes),
        ("A window drawn again from another thread is painted all the while", A_window_drawn_again_from_another_thread_is_painted_all_the_while),
        ("A timer busier than its own time leaves the others their turn", A_timer_busier_than_its_own_time_leaves_the_others_their_turn));

    private static nint Made(string words)
    {
        fixed (char* name = "Static", text = words)
        {
            return WindowCalls.CreateWindowExW(0, name, text, Popup | Visible, 100, 100, 60, 40, 0, 0, 0, 0);
        }
    }

    /// <summary>Another thread's work, begun; what it threw is thrown here as it is waited for.</summary>
    private static Action Beside(Action does)
    {
        Exception? thrown = null;
        Thread thread = new(() =>
        {
            try
            {
                does();
            }
            catch (Exception failed)
            {
                thrown = failed;
            }
        });
        thread.Start();
        return () =>
        {
            thread.Join();
            Assert.True(thrown is null, $"what another thread asked of a window threw: {thrown}");
        };
    }

    private static void A_call_its_caller_gave_up_never_runs_on_what_is_the_callers_again()
    {
        const int Room = 32;
        nint window = Made("its words");
        MessageQueue queue = Desk.Mine;
        TimeSpan most = queue.MostSent;
        char* into = stackalloc char[Room];
        new Span<char>(into, Room).Fill(Untouched);
        nint given = (nint)into;
        try
        {
            queue.MostSent = Soon;
            int told = -1;
            Beside(() => told = WindowCalls.GetWindowTextW(window, (char*)given, Room))();
            Assert.Equal(0, told);
            while (queue.Take(0, 0, 0, remove: true, out Message message) && message.Number != Wm.Paint)
            {
            }
            Assert.True(new Span<char>(into, Room).IndexOfAnyExcept(Untouched) < 0, "a window's words were written where its asker no longer waited for them");
        }
        finally
        {
            queue.MostSent = most;
            WindowCalls.DestroyWindow(window);
        }
    }

    private static void A_call_that_runs_already_is_waited_for_however_long_it_takes()
    {
        const int Answer = 7;
        MessageQueue queue = new() { MostSent = Soon };
        nint told = 0;
        bool isRun = false;
        // One given up before this thread came to it is asked again.
        while (!isRun)
        {
            Action ends = Beside(() => told = queue.Send(() =>
            {
                isRun = true;
                long began = Stopwatch.GetTimestamp();
                SpinWait.SpinUntil(() => Stopwatch.GetElapsedTime(began) > 2 * Soon);
                return Answer;
            }));
            queue.Wait(-1);
            queue.Take(0, 0, 0, remove: true, out _);
            ends();
        }
        Assert.Equal(Answer, told);
    }

    private static void A_window_drawn_again_from_another_thread_is_painted_all_the_while()
    {
        const int Paints = 4000;
        nint window = Made("painted");
        try
        {
            bool isOver = false;
            Action ends = Beside(() =>
            {
                Rect part = new(3, 3, 20, 20);
                while (!Volatile.Read(ref isOver))
                {
                    PaintCalls.InvalidateRect(window, &part, 1);
                    PaintCalls.ValidateRect(window, &part);
                    PaintCalls.InvalidateRect(window, null, 1);
                }
                PaintCalls.InvalidateRect(window, &part, 1);
            });
            try
            {
                for (int i = 0; i < Paints; i++)
                {
                    Painting painting;
                    Rect waits;
                    PaintCalls.BeginPaint(window, &painting);
                    PaintCalls.EndPaint(window, &painting);
                    PaintCalls.GetUpdateRect(window, &waits, 0);
                }
            }
            finally
            {
                Volatile.Write(ref isOver, true);
                ends();
            }
            Assert.True(PaintCalls.GetUpdateRect(window, null, 0) != 0, "what was asked for last waits no more, and is never drawn");
        }
        finally
        {
            WindowCalls.DestroyWindow(window);
        }
    }

    private static void A_timer_busier_than_its_own_time_leaves_the_others_their_turn()
    {
        const int Least = 10, Rounds = 12;
        MessageQueue queue = new();
        nint[] timers = [1, 2, 3];
        Array.ForEach(timers, id => queue.Start(1, id, Least, 0));
        List<nint> told = [];
        while (told.Count < Rounds)
        {
            // What its program does takes longer than any of them waits.
            long began = Stopwatch.GetTimestamp();
            SpinWait.SpinUntil(() => Stopwatch.GetElapsedTime(began).TotalMilliseconds > Least + 1);
            if (queue.Take(0, Wm.Timer, Wm.Timer, remove: true, out Message message))
            {
                told.Add(message.W);
            }
        }
        Assert.True(timers.All(id => told.Count(each => each == id) == Rounds / timers.Length), $"timers due together came as {string.Join(' ', told)}, and one left out never ticks");
    }
}
