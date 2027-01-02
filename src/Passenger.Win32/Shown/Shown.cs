using System.Collections.Concurrent;
using System.Diagnostics;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Keeps what the system shows of the top windows as the program has them, and the program's windows as the system has
/// placed them. With no system that shows them, nothing here does anything.</summary>
internal static class Shown
{
    /// <summary>How long a window drawn on without a rest waits to be shown again, in milliseconds.</summary>
    private const int Between = 15;

    /// <summary>What the system was last told of each window, or last told of it.</summary>
    private static readonly ConcurrentDictionary<nint, ShownWindow> Told = new();

    [ThreadStatic] private static long shownAt;

    /// <summary>What a person sees of a top window as the program draws it, from its corner: its client area where the system gives
    /// it a title bar, or it is large and has its frame past the screen's edges, else all of it.</summary>
    public static Rect FaceOf(Window top) => top.Has(Style.Caption) || (top.Has(Style.Maximize) && top.Has(Style.SizeFrame)) ? ChildMenuBar.Of(top) is null ? top.Client : new Rect(top.Client.Left, top.Client.Top - ChildMenuBar.Height, top.Client.Right, top.Client.Bottom) : new Rect(0, 0, top.Bounds.Width, top.Bounds.Height);

    /// <summary>Where on the screen what the system shows of a window is.</summary>
    public static Rect PlaceOf(Window top) => FaceOf(top).Offset(top.Bounds.Left, top.Bounds.Top);

    /// <summary>A window changed in some way a person sees: the system is told where it is one it shows and is to show otherwise.</summary>
    public static void Follow(Window window)
    {
        if (WindowSystem.It is not { } system || window.Parent is not null || window == Desk.Desktop || window.Destroyed)
        {
            return;
        }
        Told.TryGetValue(window.Handle, out ShownWindow? before);
        if (before is null && !window.IsVisible)
        {
            return;
        }
        ShownWindow now = Of(window);
        if (now == before)
        {
            return;
        }
        Told[window.Handle] = now;
        system.Put(now);
        if (before is null)
        {
            system.Icon(window.Handle, IconOf(window));
        }
        Tray.Follow(window, now.IsListed);
    }

    /// <summary>The person begins to size a window, which Windows asks for its limits then: the system has those of when the window last changed.</summary>
    public static void AskLimits(Window window)
    {
        if (WindowSystem.It is not { } system || !Told.TryGetValue(window.Handle, out ShownWindow? before))
        {
            return;
        }
        (Size least, Size most) = LimitsOf(window);
        ShownWindow now = before with { Least = least, Most = most };
        if (now != before)
        {
            Told[window.Handle] = now;
            system.Limit(window.Handle, least, most);
        }
    }

    /// <summary>Whether the system lists a window of the program's that isn't there for its icon's sake alone.</summary>
    public static bool HasListed => Told.Values.Any(each => each is { IsShown: true, IsListed: true } && Desk.Of(each.Handle) is { IsVisible: true });

    /// <summary>Whether a window of the program's own is shown, no menu, tip or one over another: also one the system was told of and has yet to bring to the screen.</summary>
    public static bool HasForm => Told.Values.Any(each => each is { IsShown: true, IsQuiet: false, Owner: 0 });

    /// <summary>Whether a window is shown as a menu that took the front itself (<see cref="ShownWindow.IsAlone"/>).</summary>
    public static bool IsAlone(Window window) => Told.TryGetValue(window.Handle, out ShownWindow? told) && told is { IsAlone: true, IsShown: true };

    private static ShownWindow Of(Window window)
    {
        (Size least, Size most) = LimitsOf(window);
        // A tool window's frame has neither button on Windows, whatever its style says of them.
        bool isKept = !window.IsVisible && Tray.Keeps(window), isTool = window.HasExtended(ExtendedStyle.ToolWindow);
        ShownWindow? before = Told.GetValueOrDefault(window.Handle);
        return new ShownWindow(window.Handle, (window.IsVisible && (before is { IsShown: true } || !Desk.IsEnding)) || isKept, PlaceOf(window), window.Text)
        {
            IsAlone = before is { IsShown: true } ? before.IsAlone : window.IsQuiet && Desk.Of(Desk.Active) is { IsVisible: false },
            IsMessage = window.State is MessageBox or TaskDialog,
            Owner = Told.TryGetValue(window.Owner, out ShownWindow? owner) && owner.IsShown ? window.Owner : 0,
            Frame = !window.Has(Style.Caption) ? ShownFrame.None : window.Has(Style.SizeFrame) ? ShownFrame.Sizable : ShownFrame.Fixed,
            State = isKept || window.Has(Style.Minimize) ? ShownState.Minimized : window.Has(Style.Maximize) ? ShownState.Maximized : ShownState.Normal,
            IsQuiet = window.IsQuiet, IsTool = isTool, CanMinimize = window.Has(Style.MinimizeBox) && !isTool, CanMaximize = window.Has(Style.MaximizeBox) && !isTool, CanClose = window.Has(Style.SystemMenu),
            IsListed = window.HasExtended(ExtendedStyle.AppWindow) || (window.Owner == 0 && !isTool), IsTopmost = window.HasExtended(ExtendedStyle.Topmost), IsEnabled = window.IsEnabled,
            Opacity = window.Opacity, IsSeenThrough = window.IsSeenThrough, Least = least, Most = most,
        };
    }

    /// <summary>What the window lets itself be sized to (WM_GETMINMAXINFO), of what a person sees of it; a most past the screens is none.</summary>
    private static (Size Least, Size Most) LimitsOf(Window window)
    {
        if (!WindowKeeper.IsHeldToLimits(window))
        {
            return default;
        }
        SizeLimits limits = WindowKeeper.LimitsOf(window);
        Rect face = FaceOf(window);
        (int across, int down) = (window.Bounds.Width - face.Width, window.Bounds.Height - face.Height);
        return (new Size(Math.Max(1, limits.Least.X - across), Math.Max(1, limits.Least.Y - down)),
            new Size(limits.Most.X >= Screen.MostWidth ? 0 : Math.Max(1, limits.Most.X - across), limits.Most.Y >= Screen.MostHeight ? 0 : Math.Max(1, limits.Most.Y - down)));
    }

    /// <summary>The system has a window elsewhere or of another size: it goes there as one the program moves does, held to what it lets
    /// itself be, and drawn at once.</summary>
    public static void Placed(Window window, Rect place, ShownState? stood = null)
    {
        if (!Told.TryGetValue(window.Handle, out ShownWindow? before) || window.Has(Style.Minimize) || (stood is { } then && then != before.State) || Same(place, PlaceOf(window)))
        {
            return;
        }
        Told[window.Handle] = before with { Place = place };
        if (Desk.Mine.Input.Dropped is { } open && open.Window.Owner == window.Handle)
        {
            // What is open under a box of it would stay where the box was.
            open.Close();
        }
        Rect face = FaceOf(window);
        (int left, int top) = (place.Left - face.Left, place.Top - face.Top);
        Rect whole = new(left, top, left + place.Width + window.Bounds.Width - face.Width, top + place.Height + window.Bounds.Height - face.Height);
        WindowKeeper.Put(window, 0, whole, Place.NoZOrder | Place.NoActivate);
        Painter.PaintNow(window, children: true);
        DrawMine(atOnce: true);
    }

    /// <summary>The calling thread's caret went somewhere, or away: the system is told where a person types, which is where its input method
    /// shows what is being composed.</summary>
    public static void CaretWent(Window window, Rect? place)
    {
        if (WindowSystem.It is { } system && Told.ContainsKey(window.Top.Handle))
        {
            Rect face = FaceOf(window.Top);
            system.Caret(window.Top.Handle, window is { IsComposedIn: true, RefusesComposing: false } && place is { } at ? at.Offset(-face.Left, -face.Top) : null);
        }
    }

    private static bool Same(Rect one, Rect other) => (one.Left, one.Top, one.Right, one.Bottom) == (other.Left, other.Top, other.Right, other.Bottom);

    /// <summary>The system made a window small, large or itself again.</summary>
    public static void Stands(Window window, ShownState state)
    {
        if (!Told.TryGetValue(window.Handle, out ShownWindow? before) || before.State == state)
        {
            return;
        }
        if (Tray.Keeps(window))
        {
            // The person took a hidden window out of the system's list: the program has it shown again.
            const int Restore = 9;
            WindowCalls.ShowWindow(window.Handle, Restore);
            return;
        }
        ShownWindow told = Told[window.Handle] = before with { State = state };
        WindowKeeper.Stand(window, state);
        if (ReferenceEquals(Told.GetValueOrDefault(window.Handle), told))
        {
            // It stood where it is to stand already, so nothing of it is to be put: the system is answered all the same, or has it down as what it was.
            WindowSystem.It?.Put(told);
        }
    }

    public static void Scaled(Window window, float scale)
    {
        if (window.Scale == scale)
        {
            return;
        }
        window.Scale = scale;
        window.Pixels?.Dispose();
        window.Pixels = null;
        Painter.Invalidate(window, children: true, frame: true);
    }

    public static void Front(Window window)
    {
        if (window.IsVisible && Told.ContainsKey(window.Handle))
        {
            if (window.Thread == Environment.CurrentManagedThreadId)
            {
                Desk.Mine.Input.Comes(window.Handle);
            }
            WindowSystem.It?.Front(window.Handle);
        }
    }

    public static void Icon(Window window)
    {
        if (Told.ContainsKey(window.Handle))
        {
            WindowSystem.It?.Icon(window.Handle, IconOf(window));
        }
    }

    private static SKBitmap? IconOf(Window window) => (Handles.Of<GdiIcon>(window.LargeIcon) ?? Handles.Of<GdiIcon>(window.SmallIcon))?.Picture;

    public static void End(Window window)
    {
        if (Told.TryRemove(window.Handle, out _))
        {
            WindowSystem.It?.End(window.Handle);
        }
    }

    /// <summary>A window is seen through otherwise than before: the system is told, and it is shown anew though nothing of it was drawn.</summary>
    public static void SeesThrough(Window window)
    {
        if (window.Parent is null && window != Desk.Desktop && !window.Destroyed)
        {
            Follow(window);
            Painter.PixelsOf(window).IsDrawnOn = true;
        }
    }

    /// <summary>Shows what was drawn on the calling thread's windows since they were shown last; while the thread is busy, only once in
    /// a while.</summary>
    public static void DrawMine(bool atOnce)
    {
        if (WindowSystem.It is not { } system || (!atOnce && Stopwatch.GetElapsedTime(shownAt).TotalMilliseconds < Between))
        {
            return;
        }
        shownAt = Stopwatch.GetTimestamp();
        foreach (Window window in Desk.Tops)
        {
            if (window.Thread == Environment.CurrentManagedThreadId && window is { IsVisible: true, Pixels: { } pixels } && (pixels.IsDrawnOn || pixels.HasBlinked) && !window.Has(Style.Minimize) && Told.ContainsKey(window.Handle))
            {
                bool isWhole = pixels.IsDrawnOn;
                (pixels.IsDrawnOn, pixels.HasBlinked) = (false, false);
                if (isWhole)
                {
                    ScreenReader.Drawn(window);
                }
                Rect face = FaceOf(window);
                SKRectI part = SKRectI.Round(new SKRect(face.Left * pixels.Scale, face.Top * pixels.Scale, face.Right * pixels.Scale, face.Bottom * pixels.Scale));
                if (SKRectI.Intersect(part, pixels.Bitmap.Info.Rect) is { IsEmpty: false } shown)
                {
                    Caret caret = Desk.Mine.Caret;
                    caret.Lay(window, pixels.Bitmap, pixels.Scale);
                    if (window.IsSeenThrough)
                    {
                        (SKBitmap picture, float scale) = SeenThrough.Of(window, pixels);
                        SKRectI seen = window.Through?.Given is null ? shown : picture.Info.Rect;
                        system.Draw(window.Handle, picture, seen, seen, scale);
                        picture.Dispose();
                    }
                    else
                    {
                        system.Draw(window.Handle, pixels.Bitmap, shown, isWhole ? shown : SKRectI.Intersect(shown, caret.PartOf(window, pixels.Bitmap, pixels.Scale)), pixels.Scale);
                    }
                    caret.Lay(window, pixels.Bitmap, pixels.Scale);
                }
            }
        }
    }
}
