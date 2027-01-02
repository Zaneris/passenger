using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What shows the program's top windows to a person, as windows of the system it runs on; none where they live in memory
/// alone, drawn for whoever asks for their pictures. Each call comes from the window's own thread and never waits for the
/// system's, and what is handed over is a value or is copied before the call returns. What the system hears of a window it
/// says to <see cref="Heard"/>, from any thread.</summary>
internal abstract class WindowSystem
{
    /// <summary>The system in force, set before the program makes its first window and kept from then on.</summary>
    public static WindowSystem? It { get; set; }

    /// <summary>The screens there are, the first the main one.</summary>
    public abstract IReadOnlyList<ShownScreen> Screens { get; }

    /// <summary>Shows a window as told, or changes the one it shows to be so.</summary>
    public abstract void Put(ShownWindow window);

    /// <summary>How small and how large a window may be made from now on, wherever it is by now.</summary>
    public virtual void Limit(nint window, Size least, Size most)
    {
    }

    /// <summary>Brings a window to the front and gives it the keys.</summary>
    public abstract void Front(nint window);

    /// <summary>Says once more, after a while, that a window is in front, if it still is.</summary>
    public virtual void LookAgain(nint window, TimeSpan after)
    {
    }

    /// <summary>Asks for the person's eye for a window that isn't in front, or takes that back.</summary>
    public virtual void Call(nint window, bool does)
    {
    }

    /// <summary>A key of the system's own that the program had first, and left (<see cref="ThreadInput.LeftOver"/>).</summary>
    public virtual void LeftOver(int key)
    {
    }

    /// <summary>Makes the system's own sound for what a person can't do now.</summary>
    public virtual void Beep()
    {
    }

    /// <summary>A window's picture for its title bar and wherever the system lists windows; none for the system's own.</summary>
    public abstract void Icon(nint window, SKBitmap? icon);

    /// <summary>What a window shows from now on: that part of its pixels, so many of them to a unit, of which no more than <paramref name="changed"/>
    /// is other than it was.</summary>
    public abstract void Draw(nint window, SKBitmap pixels, SKRectI part, SKRectI changed, float scale);

    /// <summary>The mouse's look while something is dragged, told as the system's cursors are, by numbers of our own but for the last.</summary>
    public const int MovingCursor = 1, CopyingCursor = 2, LinkingCursor = 3, RefusingCursor = 32648;

    /// <summary>The mouse's look over the program's windows: one of the system's cursors by its number (IDC_), or none.</summary>
    public abstract void Cursor(int? cursor);

    /// <summary>Where on what a window shows a person types now, for an input method to show what it composes beside it; none where nothing typed
    /// is text.</summary>
    public virtual void Caret(nint window, Rect? place)
    {
    }

    /// <summary>Puts what a program copied on the system's clipboard, or nothing, which takes away what is there.</summary>
    public virtual void PutClip(Clipped? given)
    {
    }

    /// <summary>Whether what the program put on the system's clipboard is there still, else what is there now, its text alone where no more is
    /// asked for; the one call that waits for the system, for a moment at most.</summary>
    public virtual (bool IsOurs, Clipped? Now) Clip(bool textAlone) => (true, null);

    /// <summary>Something is dragged from one of the program's windows from here on: the way it can go to other programs' by the program's own mouse; null where there is none.</summary>
    public virtual DragWay? Drags() => null;

    /// <summary>Whether what the program drags can go on over other programs' windows by the system's mouse, which has it from there on (<see cref="DragOut"/>).</summary>
    public virtual bool LetsOut => false;

    /// <summary>Drags what the program has on over other programs' windows, from one of its own, until it is dropped or taken back: what was done with it
    /// (DROPEFFECT_), said on any thread.</summary>
    public virtual void DragOut(nint window, Clipped what, uint allowed, Action<uint> done) => done(0);

    /// <summary>Takes a window along with the mouse whose left button the person holds, until it is let go of, or one of its edges.</summary>
    /// <param name="edge">Which edge (WMSZ_): the left 1, the right 2, and either with the top 3 or the foot 6 more; 0 moves the window.</param>
    public virtual void TakeAlong(nint window, int edge)
    {
    }

    /// <summary>Asks for a key wherever the person is, each time told by its number (<see cref="Heard.Hotkey"/>): what the system makes of that, which is waited for a
    /// moment.</summary>
    /// <param name="withSystems">Whether the system's own key is held with it: Windows', a Mac's Command.</param>
    public virtual KeyTaken TakeKey(int number, int key, HeldKeys held, bool withSystems) => KeyTaken.InFront;

    public virtual void LetGoOfKey(int number)
    {
    }

    /// <summary>What a part of the screen shows, every program's windows with it, and how many pixels there are to a unit; null where the system gives that to no program
    /// unasked.</summary>
    public virtual (SKBitmap Pixels, float Scale)? Screened(Rect part) => null;

    /// <summary>A page over whichever window it is placed on, which says to <paramref name="heard"/> what becomes of it; null where nothing shows any.</summary>
    public virtual ShownPage? Page(IPageHeard heard) => null;

    /// <summary>The folder that what pages keep for this program is in; null where nothing is kept.</summary>
    public virtual string? PagesFolder => null;

    /// <summary>What there is in a window for who reads the screen, all of it, each time something of it changed; said only once a reader came (<see cref="Heard.ReaderCame"/>).</summary>
    public virtual void Said(nint window, Said said)
    {
    }

    /// <summary>What has the keys now, in a window as a reader was told of it.</summary>
    public virtual void SaidKeys(nint window, SaidKey key)
    {
    }

    /// <summary>Words the program has a reader say.</summary>
    public virtual void Announce(nint window, string words, bool isUrgent)
    {
    }

    public abstract void End(nint window);

    /// <summary>Whether icons of programs are shown now in what is this system's notification area; <see cref="Heard.IconsCame"/> says of each change.</summary>
    public virtual bool ShowsIcons => false;

    /// <summary>Shows an icon there, or changes the one it shows.</summary>
    public virtual void PutIcon(ShownIcon icon)
    {
    }

    public virtual void EndIcon(IconKey icon)
    {
    }

    /// <summary>Tells the person something as the system's own notifications do; what becomes of it, <see cref="Heard.OfNote"/> says where the
    /// system does.</summary>
    public virtual void Note(ShownNote note)
    {
    }

    /// <summary>Asks the person for files or folders with the system's own panel over a window; the answer comes later, on any thread.</summary>
    public abstract void Ask(FilesAsked asked, Action<FilesChosen> answered);
}

/// <summary>One screen in the units windows are placed in, 96 an inch: all of it, what the system's bars leave free, and how many
/// pixels it has to a unit.</summary>
internal readonly record struct ShownScreen(Rect Whole, Rect Work, float Scale);

/// <summary>The frame the system gives a window: none, one of a fixed size, or one it is sized by.</summary>
internal enum ShownFrame
{
    None,
    Fixed,
    Sizable,
}

internal enum ShownState
{
    Normal,
    Minimized,
    Maximized,
}

/// <summary>A top window as a person sees it: where what the program draws of it stands, in units and without the system's
/// frame, and what the system's frame says and lets one do.</summary>
internal sealed record ShownWindow(nint Handle, bool IsShown, Rect Place, string Title)
{
    /// <summary>The shown window it stays in front of; zero for none.</summary>
    public nint Owner { get; init; }

    public ShownFrame Frame { get; init; }

    public ShownState State { get; init; }

    /// <summary>Whether it was shown without taking the front, as a menu or a tip is.</summary>
    public bool IsQuiet { get; init; }

    /// <summary>Whether it is a menu nobody's window stands behind, as that of an icon in the notification area: it takes the system's front
    /// itself, so a press elsewhere is heard of and closes it.</summary>
    public bool IsAlone { get; init; }

    /// <summary>Whether it is a message box or a task dialog: who reads the screen is told what it says as it comes.</summary>
    public bool IsMessage { get; init; }

    /// <summary>Whether its title bar is a tool window's, low and with nothing but a way to close it.</summary>
    public bool IsTool { get; init; }

    public bool CanMinimize { get; init; }

    public bool CanMaximize { get; init; }

    public bool CanClose { get; init; }

    /// <summary>Whether the system lists it among the windows one switches between.</summary>
    public bool IsListed { get; init; }

    public bool IsTopmost { get; init; }

    /// <summary>Whether it takes the mouse and the keys: one a modal window stands over does not.</summary>
    public bool IsEnabled { get; init; }

    /// <summary>How much of it hides what is behind, from 0 to 1.</summary>
    public double Opacity { get; init; }

    /// <summary>Whether its pixels say each how solid it is, and a press goes through it where nothing is seen.</summary>
    public bool IsSeenThrough { get; init; }

    /// <summary>The least and the most it may be sized to; zero where nothing holds it.</summary>
    public Size Least { get; init; }

    public Size Most { get; init; }
}
