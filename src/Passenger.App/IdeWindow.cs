using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Passenger.App.AtSpi;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Every window the IDE opens, fitted to the working area of a screen by one rule (<see cref="WindowFit"/>): no
/// larger than the area, down to its least size, and wholly on it. Its least is its content's at the display scale: the
/// MinWidth and MinHeight it is given before it shows, or held at since (<see cref="HoldAtLeast"/>), are in its content's
/// own units, as large as the scale draws them (<see cref="Rescaled"/>). One shown over an owner (a dialog, a diff, a
/// floating tool window) fits its owner's screen as it shows, centred over the owner as it asked, kept where it was
/// placed otherwise; one shown with no owner (a project window, an editor window, a tool window in a window of its own)
/// is fitted by its opener before it shows (<see cref="FitToScreen"/>, <see cref="FitWithin"/>, <see cref="FitOver"/>).
/// Fitted before the platform reports its frame, it is fitted again with the frame the platform reports, unless it shows
/// maximized or full screen (<see cref="ShowsIn"/>).</summary>
public abstract partial class IdeWindow : Window
{
    private bool fitted;

    /// <summary>Whether the platform has shown the window, so that its frame is the one the platform reports.</summary>
    private bool opened;

    /// <summary>The fit made with the frame guessed, made again once the window shows and again as the platform first
    /// reports its frame; null once made with the frame reported.</summary>
    private Fitting? following;

    /// <summary>Maximized or full screen as it was asked to show (<see cref="ShowsIn"/>) until the platform first tells
    /// its state once shown, as X11's does only once its window manager has taken it; normal where none was asked.</summary>
    private WindowState asked;

    /// <summary>The display scale its content is drawn at, as its layout transform last took it.</summary>
    private double scale = 1;

    /// <summary>Its content's least size in the content's own units, taken from its MinWidth and MinHeight as the display
    /// scale first reaches it, unless held at one before; null until then.</summary>
    private Size? least;

    /// <param name="asks">Whether it asks the person, taking their keys (a dialog, a diff): one an agent's action would open
    /// as it runs is refused, and one work it started opens later comes without the keys (<see cref="AgentAsks.Dialog"/>),
    /// a modal one refused as it shows. A tool window's own window asks nothing.</param>
    protected IdeWindow(bool asks = true)
    {
        if (asks && AgentAsks.Dialog())
        {
            ShowActivated = false;
        }
        FollowLanguage(this, EventArgs.Empty);
        UiLanguage.Changed += FollowLanguage;
        Closed += (_, _) => UiLanguage.Changed -= FollowLanguage;
        if (OperatingSystem.IsLinux())
        {
            AccessibilityBus.Follow(this);
        }
        // Its template applied before the platform takes its size, so the display scale its content takes grows that first.
        AddHandler(WindowOpenedEvent, (_, _) =>
        {
            ApplyStyling();
            ApplyTemplate();
        });
    }

    /// <summary>Lays the window out in the direction the language in force reads: right to left for one written so, as the
    /// mirrored pseudo-locale shows every window ahead of such a language, its text in that language's letter forms.</summary>
    private void FollowLanguage(object? sender, EventArgs e)
    {
        FlowDirection = UiLanguage.InForce.RightToLeft ? Avalonia.Media.FlowDirection.RightToLeft : Avalonia.Media.FlowDirection.LeftToRight;
        LetterForms.TakeInForce(this);
    }

    /// <summary>Fits the window to the screen most of it stands on when it keeps its place, else the primary, before it is
    /// shown: a frame whose top-left edge lies over a neighbouring screen stays on its own.</summary>
    public void FitToScreen(bool keepPlace)
    {
        Screen? screen = (keepPlace ? Screens.ScreenFromBounds(new PixelRect(Position, PixelSize.FromSize(Asked(), Screens.ScreenFromPoint(Position)?.Scaling ?? 1))) : null)
            ?? Screens.Primary;
        if (screen is not null)
        {
            FitWithin(screen.WorkingArea, screen.Scaling, keepPlace);
        }
    }

    /// <summary>The state the window shows in, asked before it is shown: maximized or full screen, it is never moved or
    /// fitted again once shown, whatever the platform tells of its state by then, and keeps the bounds it was fitted to for
    /// when it is restored.</summary>
    public void ShowsIn(WindowState state)
    {
        asked = state is WindowState.Maximized or WindowState.FullScreen ? state : WindowState.Normal;
        WindowState = state;
    }

    /// <summary>Whether it stands maximized or full screen, or was asked to and the platform has told nothing since.</summary>
    private bool Whole => WindowState != WindowState.Normal || asked != WindowState.Normal;

    /// <summary>Fits the window inside a screen's working area (in its pixels, at its scaling) before it is shown: centred
    /// on the area, or where it keeps its place (a window cascaded past the area's edge, one placed on a larger screen)
    /// only moved back onto it.</summary>
    public void FitWithin(PixelRect area, double scaling, bool keepPlace) =>
        Fit(area, scaling, area, keepPlace ? Position : null, Asked());

    /// <summary>Fits the window to the screen of another of the IDE's windows, centred over it, before it is shown.</summary>
    public void FitOver(Window over)
    {
        if (ScreenOf(over) is { } screen)
        {
            Fit(screen.WorkingArea, screen.Scaling, FrameOf(over), null, Asked());
        }
    }

    /// <summary>Its content's least size in the content's own units, which the window holds at the display scale.</summary>
    public Size Least => least ?? new Size(MinWidth, MinHeight);

    /// <summary>Whether it keeps the size its person gave it as the display scale changes, its least alone following the
    /// scale, where a dialog asks for room for the same controls at their new size.</summary>
    protected virtual bool KeepsItsSize => false;

    /// <summary>The window's content now drawn at <paramref name="next"/> (its layout transform's scale, told as it first
    /// takes one and at each change): its least is held at that scale, and unless it keeps its size it asks for its size
    /// grown by as much as the scale (a side sized to its content grows with it).</summary>
    public void Rescaled(double next)
    {
        least ??= new Size(MinWidth, MinHeight);
        double ratio = next / scale;
        scale = next;
        Hold(least.Value, KeepsItsSize ? 1 : ratio);
    }

    /// <summary>Its content's least size, in the content's own units, held at the display scale.</summary>
    public void HoldAtLeast(Size least)
    {
        this.least = least;
        Hold(least, 1);
    }

    /// <summary>The window's MinWidth and MinHeight made its content's least at the display scale, as far as its screen's
    /// working area holds them inside the frame, and its size grown by <paramref name="ratio"/>: shown, it is fitted to its
    /// screen again where it stands, grown to the least where smaller; not yet shown, it fits as it opens.</summary>
    private void Hold(Size content, double ratio)
    {
        Screen? screen = IsVisible ? ScreenOf(this) : Screens.ScreenFromPoint(Position) ?? Screens.Primary;
        Size frame = Frame();
        Size scaled = new(content.Width * scale, content.Height * scale);
        Size held = screen is null ? scaled : new Size(Math.Min(scaled.Width, Math.Floor((screen.WorkingArea.Width / screen.Scaling) - frame.Width)),
            Math.Min(scaled.Height, Math.Floor((screen.WorkingArea.Height / screen.Scaling) - frame.Height)));
        if (!opened)
        {
            if (double.IsFinite(Width))
            {
                Width *= ratio;
            }
            if (double.IsFinite(Height))
            {
                Height *= ratio;
            }
            (MinWidth, MinHeight) = (held.Width, held.Height);
            return;
        }
        if (ratio == 1 && held == new Size(MinWidth, MinHeight))
        {
            return;
        }
        // The least first, so a smaller scale's size is not held to the larger least it leaves.
        (MinWidth, MinHeight) = (held.Width, held.Height);
        Refit(new Size(Math.Max(ClientSize.Width * ratio, MinWidth), Math.Max(ClientSize.Height * ratio, MinHeight)));
    }

    /// <summary>A shown window, neither maximized nor full screen, asking for a new size, kept where it stands but moved back
    /// onto its screen's area; one not yet shown is fitted as it opens.</summary>
    private void Refit(Size wanted)
    {
        if (!opened || Whole || ScreenOf(this) is not { } screen)
        {
            return;
        }
        if (!SizeToContent.HasFlag(SizeToContent.Width))
        {
            Width = wanted.Width;
        }
        if (!SizeToContent.HasFlag(SizeToContent.Height))
        {
            Height = wanted.Height;
        }
        Fit(screen.WorkingArea, screen.Scaling, screen.WorkingArea, Position, wanted);
    }

    /// <summary>An owner is given as the window shows, once its size is laid out (its content's, where it sizes to it) and
    /// before it is placed: it fits the owner's screen then, the first time it shows. The platform's first word of its
    /// state once shown ends the state it was asked to show in.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && opened)
        {
            asked = WindowState.Normal;
        }
        if (change.Property == OwnerProperty && change.NewValue is Window owner && !fitted && ScreenOf(owner) is { } screen)
        {
            fitted = true;
            PixelPoint? at = WindowStartupLocation == WindowStartupLocation.Manual ? Position : null;
            PixelRect over = WindowStartupLocation == WindowStartupLocation.CenterOwner ? FrameOf(owner) : screen.WorkingArea;
            // Placed by hand on a screen other than its owner's, it fits the screen it was placed on.
            Screen on = at is { } place ? Screens.ScreenFromPoint(place) ?? screen : screen;
            Fit(on.WorkingArea, on.Scaling, over, at, ClientSize);
        }
    }

    /// <summary>Once the window shows, the fit made with the frame guessed is made again with the frame the platform
    /// reports, or with none where it reports none yet.</summary>
    protected override void OnOpened(EventArgs e)
    {
        opened = true;
        // Opened maximized or full screen, or asked to, it keeps the bounds it was fitted to for when it is restored.
        if (Whole)
        {
            following = null;
        }
        if (following is { } fitting)
        {
            Fit(fitting, ClientSize);
            // X11's window manager gives the frame only once it has mapped the window: fitted again then.
            following = FrameSize is null ? fitting : null;
        }
        base.OnOpened(e);
        // A window that comes without the keys (a notification, an agent's question) is heard where the person is.
        if (!ShowActivated)
        {
            Announcer.TellOpened(this);
        }
        GiveKeysAsItOpens();
    }

    /// <summary>The platform reports the frame of a window shown with none reported: the window is fitted again with
    /// it, unless it has been maximized or minimized since.</summary>
    protected override void OnResized(WindowResizedEventArgs e)
    {
        base.OnResized(e);
        if (opened && following is { } fitting && FrameSize is not null && !Whole)
        {
            Fit(fitting, ClientSize);
        }
    }

    /// <summary>The size the window asks for before it is shown: its Width and Height, else its least.</summary>
    private Size Asked() => new(double.IsNaN(Width) ? MinWidth : Width, double.IsNaN(Height) ? MinHeight : Height);

    private void Fit(PixelRect area, double scaling, PixelRect over, PixelPoint? at, Size wanted) =>
        Fit(new Fitting(area, scaling, over, at), wanted);

    private void Fit(Fitting fitting, Size wanted)
    {
        following = opened ? null : fitting;
        (PixelRect area, double scaling, PixelRect over, PixelPoint? at) = fitting;
        Size frame = Frame();
        WindowFit.Fitted fit = WindowFit.Within(Box(area), scaling, (wanted.Width, wanted.Height), (MinWidth, MinHeight),
            (frame.Width, frame.Height), Box(over), at is { } place ? (place.X, place.Y) : null);
        Size size = new(fit.Width, fit.Height);
        if (size != wanted)
        {
            // Shown, it is laid out: a side it sizes to its content keeps to the area as that content changes.
            if (IsVisible)
            {
                MaxWidth = SizeToContent.HasFlag(SizeToContent.Width) ? Math.Min(MaxWidth, fit.Width) : MaxWidth;
                MaxHeight = SizeToContent.HasFlag(SizeToContent.Height) ? Math.Min(MaxHeight, fit.Height) : MaxHeight;
                ClientSize = size;
            }
            Width = double.IsNaN(Width) && SizeToContent.HasFlag(SizeToContent.Width) ? Width : fit.Width;
            Height = double.IsNaN(Height) && SizeToContent.HasFlag(SizeToContent.Height) ? Height : fit.Height;
        }
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(fit.X, fit.Y);
    }

    /// <summary>The most a system's frame adds round a window's client area (its title bar and borders), kept free for it
    /// before the window is shown, when the frame's own size is not yet known.</summary>
    private static readonly Size SystemFrame = new(16, 40);

    /// <summary>What the window's frame adds round its client area: once shown, what the platform reports, nothing
    /// where it reports no frame; before, nothing where its content takes the title bar's place, else the system's
    /// most.</summary>
    private Size Frame()
    {
        if (!opened)
        {
            return ExtendClientAreaToDecorationsHint ? default : SystemFrame;
        }
        Size reported = FrameSize ?? ClientSize;
        return new Size(Math.Max(0, reported.Width - ClientSize.Width), Math.Max(0, reported.Height - ClientSize.Height));
    }

    private static Screen? ScreenOf(Window window) =>
        window.Screens.ScreenFromWindow(window) ?? window.Screens.ScreenFromPoint(window.Position) ?? window.Screens.Primary;

    /// <summary>A shown window's frame in its screen's pixels.</summary>
    private static PixelRect FrameOf(Window window) =>
        new(window.Position, PixelSize.FromSize(window.FrameSize ?? window.ClientSize, window.DesktopScaling));

    private static WindowFit.Box Box(PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>What a fit is made within: a working area at its scaling, what the window is centred over, and the
    /// place it keeps, if any.</summary>
    private sealed record Fitting(PixelRect Area, double Scaling, PixelRect Over, PixelPoint? At);
}
