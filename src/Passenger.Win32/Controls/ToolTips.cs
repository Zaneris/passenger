using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The window tool tips come up in, as Windows told tests/Win32Asks' shown tips: under the mouse once it rests on what has one, over every other window,
/// never with the keys or the front, gone as the mouse goes on, a button is pressed or its time is over; or where a program shows one itself.
/// It fades neither in nor out, and one shaped as a balloon is a box over the mouse here, without its tail.</summary>
internal sealed unsafe class ToolTips : SystemControl
{
    /// <summary>What one is of (TOOLINFO): a window, or a part of one by the number its program gives it.</summary>
    private sealed class Tool
    {
        public nint Holder { get; init; }

        public nint Id { get; init; }

        public uint Flags { get; set; }

        public Rect Area { get; set; }

        /// <summary>What it says; none where its holder is asked as it comes up.</summary>
        public string? Text { get; set; }

        /// <summary>Which part of its holder the mouse is on, by the number the holder knows it by as it is asked.</summary>
        public nint? Part { get; set; }

        public bool Is(uint flag) => (Flags & flag) != 0;
    }

    /// <summary>TOOLINFO, to the last a program may leave out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Given
    {
        public int Size;
        public uint Flags;
        public nint Holder, Id;
        public Rect Area;
        public nint From;
        public char* Text;
    }

    /// <summary>NMTTDISPINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Asking
    {
        public Notice Header;
        public char* Text;
        public fixed char Room[80];
        public nint From;
        public uint Flags;
        public nint Data;
    }

    private const string ClassName = "tooltips_class32";

    /// <summary>Its styles (TTS_).</summary>
    private const uint ShowsAlways = 0x1, NoPrefix = 0x2, Balloon = 0x40;

    /// <summary>What a tool is (TTF_): a whole window, one whose mouse it is to hear of itself, one its program shows.</summary>
    private const uint IsWindow = 0x1, HearsItself = 0x10, IsTracked = 0x20;

    /// <summary>What a tool's holder is told of (TTN_).</summary>
    private const int Shows = -521, Goes = -522;

    /// <summary>What a tool's holder is asked where the tool has no words of its own (TTN_GETDISPINFO).</summary>
    public const int AsksWords = -530;

    /// <summary>Its timers: until one comes up, and until it goes by itself.</summary>
    private const nint ComesTimer = 1, GoesTimer = 2;

    /// <summary>Which of its times (TTDT_): all by the first of them, until the next tip, how long one stays, and until the first; and what each is in milliseconds.</summary>
    private const int All = 0, Next = 1, Stays = 2, Comes = 3;

    /// <summary>The room round its words, and what a title and a picture beside it take.</summary>
    private const int Beside = 6, Across = 13, Over = 2, Down = 5, TitleHeight = 16, PictureRoom = 21, PictureSize = 16;

    /// <summary>The room round a balloon's words, and what a program that sizes one itself is told it takes besides.</summary>
    private const int BalloonAcross = 45, BalloonDown = 30, BalloonBeside = 16, BalloonGrows = 17;

    /// <summary>How wide the words of a control's own parts may be before they are broken.</summary>
    private const int MostOfParts = 400;

    /// <summary>How far under the mouse's point it stands, as far as an arrow reaches.</summary>
    private const int UnderMouse = 19;

    [ThreadStatic] private static List<ToolTips>? all;
    [ThreadStatic] private static string? answered;

    private static readonly Face Plain = Face.Of("Segoe UI", -12, 400, italic: false), Bold = Face.Of("Segoe UI", -12, 700, italic: false);

    private readonly int[] times = [500, 100, 5000, 500];
    private readonly List<Tool> tools = [];

    /// <summary>The one the mouse is on, and whether that had its tip and has none again until the mouse was elsewhere.</summary>
    private Tool? over;
    private bool isSpent;
    private Point mouse;

    /// <summary>The one whose tip shows, the one its program shows, where that says, and when the last went.</summary>
    private Tool? current;
    private Tool? tracked;
    private Point trackedAt;
    private uint? wentAt;

    private bool isOff;
    private int mostAcross = -1;
    private string words = string.Empty;
    private string title = string.Empty;
    private int picture;
    private int groundGiven = 0xE1FFFF;
    private int inkGiven;

    public ToolTips(Window window) : base(window)
    {
        window.Style = (window.Style & ~(Style.Caption | Style.SizeFrame)) | Style.Popup;
        window.ExtendedStyle = ExtendedStyle.ToolWindow | ExtendedStyle.Topmost | ExtendedStyle.NoActivate | ExtendedStyle.Transparent;
        (all ??= []).Add(this);
    }

    protected override bool TakesKeys => false;

    protected override Face Face => FontHandle == Stock.SystemHandle ? Plain : base.Face;

    private bool IsBalloon => Window.Has(Balloon);

    /// <summary>The tips of a control's own parts, its holder asked for the words as each comes up; long words are broken into lines.</summary>
    public static ToolTips? For(Window control)
    {
        fixed (char* name = ClassName)
        {
            Creating asked = new() { Class = name, Style = Style.Popup | NoPrefix | ShowsAlways, Parent = control.Top.Handle };
            ToolTips? made = Builtin.Of<ToolTips>(WindowKeeper.Create(Builtin.Classes[ClassName], string.Empty, asked));
            if (made is not null)
            {
                made.mostAcross = MostOfParts;
                made.tools.Add(new Tool { Holder = control.Handle, Id = control.Handle, Flags = IsWindow | HearsItself });
            }
            return made;
        }
    }

    /// <summary>The mouse did something over a window of this thread.</summary>
    public static void Hear(in Message message)
    {
        if (message.Number is Wm.MouseWheel or Wm.MouseWheelAcross or Wm.MouseHover)
        {
            return;
        }
        foreach (ToolTips each in all?.ToArray() ?? [])
        {
            each.Heard(message);
        }
    }

    /// <summary>The mouse is over none of the program's windows any more.</summary>
    public static void Left()
    {
        foreach (ToolTips each in all?.ToArray() ?? [])
        {
            each.On(null);
        }
    }

    /// <summary>The mouse is on another part of a control, which has words of its own: what shows of the one before goes, and the new one's comes.</summary>
    public static void Anew(Window control, nint? part)
    {
        foreach (ToolTips each in all?.ToArray() ?? [])
        {
            if (each.tools.Find(tool => tool.Holder == control.Handle && tool.Is(IsWindow) && !tool.Is(IsTracked)) is { } tool)
            {
                tool.Part = part;
                if (each.tracked is null)
                {
                    each.mouse = Desk.Mine.Input.At;
                    each.On(null);
                    each.On(tool);
                }
            }
        }
    }

    /// <summary>One of the system's own controls' answer to what it is asked of a tool's words, however many.</summary>
    public static void Say(string words) => answered = words;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const int WithoutFront = 3;
        switch (message)
        {
            case Wm.Timer when w is ComesTimer or GoesTimer:
                Stop();
                if (w == GoesTimer)
                {
                    Go();
                }
                else if (over is { } rested && MayShow(rested))
                {
                    Show(rested, StandsAt);
                }
                isSpent = true;
                return 0;
            case Wm.MouseActivate:
                return WithoutFront;
            case Wm.NcHitTest:
                return Hit.Transparent;
            case Wm.Destroy:
                all?.Remove(this);
                return null;
            case Ttm.Activate:
                isOff = w == 0;
                if (isOff && tracked is null)
                {
                    Go();
                }
                return 0;
            case Ttm.SetDelay when w is >= All and <= Comes:
                Time((int)w, (short)l);
                return 0;
            case Ttm.GetDelay when w is >= All and <= Comes:
                return times[w == All ? Comes : (int)w];
            case Ttm.AddTool or Ttm.SetTool when l != 0:
                Take(*(Given*)l);
                return 1;
            case Ttm.DeleteTool when l != 0:
                Drop(Find(*(Given*)l));
                return 0;
            case Ttm.SetToolArea when l != 0:
                if (Find(*(Given*)l) is { } sized)
                {
                    sized.Area = ((Given*)l)->Area;
                }
                return 0;
            case Ttm.GetTool when l != 0:
                return Tell(Find(*(Given*)l), (Given*)l);
            case Ttm.GetCurrent:
                return Tell(current ?? tracked, (Given*)l);
            case Ttm.GetToolCount:
                return tools.Count;
            case Ttm.SetWords when l != 0:
                if (Find(*(Given*)l) is { } named)
                {
                    named.Text = TextOf(*(Given*)l);
                    Again(named);
                }
                return 0;
            case Ttm.Relay when l != 0:
                Heard(*(Message*)l, relayed: true);
                return 0;
            case Ttm.Track:
                Track(l == 0 ? null : Find(*(Given*)l), w != 0);
                return 0;
            case Ttm.TrackAt:
                trackedAt = new Point((short)l, (short)(l >> 16));
                if (current is not null && current == tracked)
                {
                    WindowKeeper.Put(Window, Place.Topmost, Within(trackedAt, Window.Bounds.Width, Window.Bounds.Height), Place.NoActivate | Place.NoSize);
                }
                return 0;
            case Ttm.SetMostAcross:
                int before = mostAcross;
                mostAcross = (int)l;
                return before;
            case Ttm.GetMostAcross:
                return mostAcross;
            case Ttm.SetTitle:
                (picture, title) = ((int)w, l == 0 ? string.Empty : new string((char*)l));
                return 1;
            case Ttm.GetSize when l != 0 && Find(*(Given*)l) is { } asked:
                Size size = SizeOf(asked.Text ?? words);
                return WindowKeeper.Pair(size.Width, size.Height);
            case Ttm.Adjust when l != 0:
                Adjust((Rect*)l, w != 0);
                return 1;
            case Ttm.Pop:
                Go();
                return 0;
            case Ttm.Update:
                Repaint();
                return 0;
            case Ttm.SetGround:
                groundGiven = (int)w;
                return 0;
            case Ttm.SetInk:
                inkGiven = (int)w;
                return 0;
            case Ttm.GetGround:
                return groundGiven;
            case Ttm.GetInk:
                return inkGiven;
            case >= Ttm.First and <= Ttm.Last:
                return 0;
            default:
                return null;
        }
    }

    /// <summary>A time given; the first of them gives the others, in the measure Windows has them in to one another.</summary>
    private void Time(int which, int given)
    {
        const int Tenfold = 10, Fifth = 5;
        if (which != All)
        {
            times[which] = given;
            return;
        }
        (times[Next], times[Stays], times[Comes]) = (given / Fifth, given * Tenfold, given);
    }

    private static string? TextOf(in Given given)
    {
        const nint Asks = -1;
        return (nint)given.Text == Asks ? null : given.Text is null ? string.Empty : new string(given.Text);
    }

    private Tool? Find(Given given) => tools.Find(tool => tool.Holder == given.Holder && tool.Id == given.Id);

    private void Take(in Given given)
    {
        if (Find(given) is { } held)
        {
            string? before = held.Text;
            (held.Flags, held.Area, held.Text) = (given.Flags, given.Area, TextOf(given));
            if (held.Text != before)
            {
                Again(held);
            }
            return;
        }
        tools.Add(new Tool { Holder = given.Holder, Id = given.Id, Flags = given.Flags, Area = given.Area, Text = TextOf(given) });
    }

    private void Drop(Tool? tool)
    {
        if (tool is null)
        {
            return;
        }
        if (tool == current)
        {
            Go();
        }
        (over, tracked) = (over == tool ? null : over, tracked == tool ? null : tracked);
        tools.Remove(tool);
    }

    private static nint Tell(Tool? tool, Given* into)
    {
        if (tool is null)
        {
            return 0;
        }
        if (into is not null)
        {
            (into->Flags, into->Holder, into->Id, into->Area) = (tool.Flags, tool.Holder, tool.Id, tool.Area);
        }
        return 1;
    }

    private void Heard(in Message message, bool relayed = false)
    {
        if (message.Number == Wm.MouseLeave)
        {
            if (over is { } left && message.Window == (left.Is(IsWindow) ? left.Id : left.Holder))
            {
                On(null);
            }
            return;
        }
        bool isMoved = (message.At.X, message.At.Y) != (mouse.X, mouse.Y);
        mouse = message.At;
        Tool? now = Under(message.Window, relayed);
        if (message.Number is not (Wm.MouseMove or Wm.NcMouseMove))
        {
            On(now);
            Stop();
            Go();
            isSpent = true;
        }
        else if (now != over)
        {
            On(now);
        }
        else if (isMoved && now is not null && current is null && !isSpent)
        {
            Desk.Mine.Start(Window.Handle, ComesTimer, WaitsFor(), 0);
        }
    }

    private Tool? Under(nint window, bool relayed)
    {
        if (Desk.Of(window) is not { } told)
        {
            return null;
        }
        Point at = new(mouse.X - told.ClientCorner.X, mouse.Y - told.ClientCorner.Y);
        return tools.Find(tool => !tool.Is(IsTracked) && (relayed || tool.Is(HearsItself)) && (tool.Is(IsWindow) ? tool.Id == window : tool.Holder == window && tool.Area.Holds(at)));
    }

    /// <summary>The mouse is on another one, or on none.</summary>
    private void On(Tool? tool)
    {
        if (tracked is not null && current == tracked)
        {
            over = null;
            return;
        }
        if (tool == over)
        {
            return;
        }
        Stop();
        Go();
        (over, isSpent) = (tool, false);
        if (tool is not null)
        {
            Desk.Mine.Start(Window.Handle, ComesTimer, WaitsFor(), 0);
        }
    }

    /// <summary>How long the mouse rests until one comes: soon where another has just gone.</summary>
    private int WaitsFor() => wentAt is { } went && Ticks.Now - went < times[Comes] ? times[Next] : times[Comes];

    private void Stop()
    {
        Desk.Mine.Stop(Window.Handle, ComesTimer);
        Desk.Mine.Stop(Window.Handle, GoesTimer);
    }

    private bool MayShow(Tool tool) => !isOff && Desk.Of(tool.Holder) is { IsShown: true } holder && (Window.Has(ShowsAlways) || Desk.Active == holder.Top.Handle);

    /// <summary>What a program shows itself, until it takes that away.</summary>
    private void Track(Tool? tool, bool shows)
    {
        if (!shows)
        {
            if (current is not null && current == tracked)
            {
                Go();
            }
            tracked = null;
            return;
        }
        Stop();
        Go();
        tracked = tool;
        if (tool is not null)
        {
            Show(tool, size => Within(trackedAt, size.Width, size.Height));
        }
    }

    /// <summary>Its words changed: one that shows is sized anew where it stands.</summary>
    private void Again(Tool tool)
    {
        if (tool != current)
        {
            return;
        }
        words = tool.Text ?? words;
        Size size = SizeOf(words);
        WindowKeeper.Put(Window, 0, new Rect(0, 0, size.Width, size.Height), Place.NoActivate | Place.NoZOrder | Place.NoMove);
        Repaint();
    }

    /// <summary>What it says, its holder asked where the tool doesn't say.</summary>
    private string WordsOf(Tool tool)
    {
        if (tool.Text is { } said)
        {
            return said;
        }
        Asking asking = default;
        asking.Header = new Notice { From = Window.Handle, Id = tool.Part ?? tool.Id, What = AsksWords };
        asking.Text = asking.Room;
        asking.Flags = tool.Flags;
        answered = null;
        Tell(tool, ref asking.Header);
        return answered ?? (asking.Text is null ? string.Empty : new string(asking.Text));
    }

    private static nint Tell(Tool tool, ref Notice header)
    {
        fixed (Notice* told = &header)
        {
            return Desk.Of(tool.Holder) is { } holder ? Desk.Send(holder, Wm.Notify, header.Id, (nint)told) : 0;
        }
    }

    private nint Tell(Tool tool, int what)
    {
        Notice told = new() { From = Window.Handle, Id = tool.Id, What = what };
        return Tell(tool, ref told);
    }

    /// <summary>Has one come up: sized and placed first, then its holder is told, who may size it otherwise or have none.</summary>
    private void Show(Tool tool, Func<Size, Rect> at)
    {
        words = WordsOf(tool);
        if (words.Length == 0)
        {
            return;
        }
        Size size = SizeOf(words);
        WindowKeeper.Put(Window, Place.Topmost, at(size), Place.NoActivate);
        current = tool; // no sooner, as a balloon's program makes it wider each time it is sized while it is the one there
        bool isPlaced = Tell(tool, Shows) != 0;
        if (Window.Destroyed || current != tool)
        {
            return;
        }
        Rect given = Window.Bounds;
        if (given.Width == 0 || given.Height == 0)
        {
            current = null;
            return;
        }
        if (!isPlaced)
        {
            WindowKeeper.Put(Window, 0, at(new Size(given.Width, given.Height)), Place.NoActivate | Place.NoZOrder | Place.NoSize);
        }
        WindowKeeper.Show(Window, true, quietly: true);
        if (tool != tracked)
        {
            Desk.Mine.Start(Window.Handle, GoesTimer, times[Stays], 0);
        }
    }

    private void Go()
    {
        if (current is not { } shown)
        {
            return;
        }
        if (Window.IsVisible)
        {
            Tell(shown, Goes);
            wentAt = Ticks.Now;
        }
        current = null;
        WindowKeeper.Show(Window, false);
    }

    /// <summary>Under the mouse, or over it where the screen ends; a balloon over it, and under it where there is no room.</summary>
    private Rect StandsAt(Size size)
    {
        Rect room = RoomAt(mouse);
        bool fitsUnder = mouse.Y + UnderMouse + size.Height <= room.Bottom, fitsOver = mouse.Y - size.Height >= room.Top;
        int top = (IsBalloon ? !fitsOver : fitsUnder) ? mouse.Y + UnderMouse : mouse.Y - size.Height;
        int left = Math.Min(mouse.X - (IsBalloon ? BalloonBeside : 0), room.Right - 1 - size.Width);
        return Within(new Point(left, top), size.Width, size.Height);
    }

    /// <summary>At a place, or as near as the screen that is on has room for.</summary>
    private static Rect Within(Point at, int width, int height)
    {
        Rect room = RoomAt(at);
        (int left, int top) = (Math.Max(room.Left, Math.Min(at.X, room.Right - width)), Math.Max(room.Top, Math.Min(at.Y, room.Bottom - height)));
        return new Rect(left, top, left + width, top + height);
    }

    /// <summary>What a screen's bars leave free, or all of it where the place is on one of them.</summary>
    private static Rect RoomAt(Point at)
    {
        ShownScreen screen = Screen.All[Screen.IndexOf(new Rect(at.X, at.Y, at.X + 1, at.Y + 1))];
        return screen.Work.Holds(at) ? screen.Work : screen.Whole;
    }

    private Lines Lay(string text, Rect area)
    {
        uint format = (Window.Has(NoPrefix) ? TextFormat.NoPrefix : TextFormat.HidePrefix) | (mostAcross < 0 ? TextFormat.SingleLine : TextFormat.WordBreak | TextFormat.ExpandTabs);
        return new Lines(Face, text, area, format);
    }

    private Size SizeOf(string text)
    {
        Rect laid = Lay(text, new Rect(0, 0, mostAcross < 0 ? int.MaxValue / 2 : mostAcross, 0)).Bounds;
        bool isTitled = title.Length > 0;
        int wide = Math.Max(laid.Width, isTitled ? Bold.Width(title, kerned: true) : 0) + (isTitled && picture != 0 ? PictureRoom : 0);
        return new Size(wide + (IsBalloon ? BalloonAcross : Across), laid.Height + (isTitled ? TitleHeight : 0) + (IsBalloon ? BalloonDown : Down));
    }

    /// <summary>The room its words have to the whole of it, or back.</summary>
    private void Adjust(Rect* area, bool toWhole)
    {
        int way = toWhole ? 1 : -1, right = IsBalloon ? 0 : Across - Beside, down = IsBalloon ? BalloonGrows : Down - Over;
        (int left, int over) = IsBalloon ? (0, 0) : (Beside, Over);
        *area = new Rect(area->Left - (way * left), area->Top - (way * over), area->Right + (way * right), area->Bottom + (way * down));
    }

    /// <summary>The picture before its title: of something to know, a warning, or something gone wrong.</summary>
    private void DrawPicture(SKCanvas canvas, Rect at)
    {
        const nint Wrong = 32513, Warns = 32515, Informs = 32516;
        nint icon = IconCalls.LoadIconW(0, picture switch { 1 => Informs, 2 => Warns, _ => Wrong });
        if (Handles.Of<GdiIcon>(icon) is { } drawn)
        {
            using SKImage image = SKImage.FromBitmap(drawn.Picture);
            canvas.DrawImage(image, at, new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        IconCalls.DestroyIcon(icon);
    }

    protected override void Draw(DeviceContext context)
    {
        const uint Fill = 0xFFF9F9F9, Line = 0xFFE5E5E5, BalloonFill = 0xFFFFFFFF, BalloonLine = 0xFF767676, Ink = 0xFF575757;
        context.Draw(canvas => Shapes.Box(canvas, Client, IsBalloon ? BalloonFill : Fill, IsBalloon ? BalloonLine : Line));
        (int left, int top) = IsBalloon ? (BalloonBeside, BalloonDown / 2) : (Beside, Over);
        if (title.Length > 0)
        {
            if (picture != 0)
            {
                Rect at = new(left, top, left + PictureSize, top + PictureSize);
                context.Draw(canvas => DrawPicture(canvas, at));
                left += PictureRoom;
            }
            context.State.TextColor = new SKColor(Ink);
            new Lines(Bold, title, new Rect(left, top, Client.Right, top + TitleHeight), TextFormat.NoPrefix | TextFormat.SingleLine).Draw(context);
            top += TitleHeight;
        }
        context.State.TextColor = new SKColor(Ink);
        Lay(words, new Rect(left, top, mostAcross < 0 ? Client.Right : Math.Max(Client.Right, left + mostAcross), Client.Bottom)).Draw(context);
    }
}
