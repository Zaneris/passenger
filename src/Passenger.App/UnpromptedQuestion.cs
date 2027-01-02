using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A question Passenger asks of its own accord (a first-time question, the offer to connect agents), one at a time
/// in every window of this Passenger, never taking the keys. Another's moment that comes while one shows passes without
/// asking, and it waits for its next. It counts as asked once the person answered or closed it, or it stood in front of
/// them for <see cref="Read"/>, so one left unanswered is not asked again; one that went with its window or its folder
/// before then was never seen, and is. A UI-thread object.</summary>
public sealed class UnpromptedQuestion
{
    /// <summary>How long a question stands in sight in a window with the keys before it counts as read.</summary>
    public static readonly TimeSpan Read = TimeSpan.FromSeconds(5);

    private readonly Window owner;
    private readonly Func<bool> stands;
    private readonly Func<bool> hasKeys;
    private readonly Action close;
    private readonly Action asked;
    private readonly Debounce reading;
    private bool counted;

    /// <param name="stands">Whether it is on screen in its window, wherever the keys are.</param>
    private UnpromptedQuestion(Window owner, Func<bool> stands, Func<bool> hasKeys, Action close, Action asked)
    {
        this.owner = owner;
        this.stands = stands;
        this.hasKeys = hasKeys;
        this.close = close;
        this.asked = asked;
        reading = new Debounce(Read, () =>
        {
            if (stands() && hasKeys())
            {
                Count();
            }
            Follow(null, EventArgs.Empty);
            return Task.CompletedTask;
        }, unheld: "a person reads it for as long as they do");
        // One asked already that nobody sees gives way (IsInTheWay).
        Showing?.TakeBack();
        Showing = this;
        owner.Activated += Follow;
        owner.Deactivated += Follow;
        Follow(null, EventArgs.Empty);
    }

    /// <summary>The question showing now, in whichever window; null with none.</summary>
    public static UnpromptedQuestion? Showing { get; private set; }

    /// <summary>Whether a question shows that another may not come beside: any but one asked already whose place is out of
    /// sight (its tool window hidden), which gives way.</summary>
    public static bool IsInTheWay => Showing is { } now && !(now.counted && !now.stands());

    /// <summary>Whether it went without the person: with its window, its folder or the program, or its moment past.</summary>
    public bool WasTaken { get; private set; }

    /// <summary>Shows a question in a window of its own over <paramref name="owner"/>, none showing; <paramref name="asked"/>
    /// runs once, as it counts as asked.</summary>
    public static UnpromptedQuestion Show(IdeWindow asking, Window owner, Action asked)
    {
        UiThread.Check();
        UnpromptedQuestion question = new(owner, () => true, () => asking.IsActive || owner.IsActive, asking.Close, asked);
        // Closed with the window or the program under it, it was not the person who closed it.
        asking.Closing += (_, e) => question.WasTaken |= e.CloseReason != WindowCloseReason.WindowClosing;
        asking.Closed += (_, _) => question.Gone();
        asking.Activated += question.Follow;
        asking.Deactivated += question.Follow;
        asking.ShowActivated = false;
        asking.Show(owner);
        return question;
    }

    /// <summary>Stands a question over what it is about in <paramref name="owner"/>, none showing, until it is answered
    /// (<see cref="Gone"/>) or taken back.</summary>
    public static UnpromptedQuestion Show(QuestionPlace place, Window owner, Action asked)
    {
        UiThread.Check();
        return new(owner, () => place.IsInSight, () => owner.IsActive, place.Clear, asked);
    }

    /// <summary>Takes the question away unanswered: what it asks about is gone (its folder left), or its moment is past.</summary>
    public void TakeBack()
    {
        WasTaken = true;
        close();
        Gone();
    }

    /// <summary>The question held from counting as read until let go, for a test of one gone before it was.</summary>
    public IDisposable HoldUnread() => reading.HoldOpen();

    /// <summary>The question is gone from where it stood: the next may come.</summary>
    public void Gone()
    {
        if (Showing != this)
        {
            return;
        }
        Showing = null;
        reading.Stop();
        owner.Activated -= Follow;
        owner.Deactivated -= Follow;
        if (!WasTaken)
        {
            Count();
        }
    }

    private void Follow(object? sender, EventArgs e)
    {
        if (Showing != this || counted)
        {
            return;
        }
        if (!hasKeys())
        {
            reading.Stop();
        }
        else if (!reading.IsWaiting)
        {
            reading.Restart();
        }
    }

    private void Count()
    {
        if (!counted)
        {
            counted = true;
            asked();
        }
    }
}
