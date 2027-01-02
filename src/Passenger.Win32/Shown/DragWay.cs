namespace Passenger.Win32;

/// <summary>The way to other programs' windows for what is dragged out of this one's, where the mouse and the keys stay the program's all the while: who drags is asked at each move whether it
/// goes on, and may take it back anywhere. Asked by the thread that drags, from the first moment of the drag to its end.</summary>
internal abstract class DragWay
{
    /// <summary>The mouse is where it is now: what the window under it would do with what is dragged (DROPEFFECT_), as far as that has said so; null where that window is the program's own.</summary>
    /// <param name="what">What is dragged, read once it is first over another program's window.</param>
    /// <param name="wants">What the keys ask to be done with it, of <paramref name="allowed"/>.</param>
    public abstract uint? Over(Func<Clipped> what, uint wants, uint allowed);

    /// <summary>The button went up over another program that takes nothing of it, which the system has told nobody: it is dropped nowhere, wherever the mouse is by now.</summary>
    public abstract bool IsLetGo { get; }

    /// <summary>It is dropped where it was last: what was done with it, said on any thread once the other program has said so, or a while after it said nothing.</summary>
    public abstract void Drop(uint allowed, Action<uint> done);

    /// <summary>Nothing is dragged any more; what wasn't dropped is taken back.</summary>
    public abstract void End();
}
