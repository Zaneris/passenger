using System.Diagnostics;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Win32;
using Rect = Passenger.Win32.Rect;
using Size = Passenger.Win32.Size;
using Window = Avalonia.Controls.Window;

namespace Passenger.FormsWindows;

/// <summary>One of the program's top windows as the system shows it.</summary>
internal abstract class ShownForm(ShownWindow window, Pixels pixels)
{
    public Face Face { get; } = new(window.Handle, pixels);

    public bool IsAlone { get; } = window.IsAlone;

    public abstract bool IsShown { get; }

    public abstract void Put(ShownWindow now);

    public virtual void Limit(Size least, Size most)
    {
    }

    public virtual void Front()
    {
    }

    /// <summary>Asks for the person's eye, or takes that back.</summary>
    public virtual void Call(bool does)
    {
    }

    /// <summary>Goes along with the mouse, whose left button is held, or an edge of it does (<see cref="WindowSystem.TakeAlong"/>).</summary>
    public virtual void TakeAlong(int edge)
    {
    }

    public virtual void Icon(byte[]? png)
    {
    }

    public abstract void End();
}

/// <summary>A menu, a list that drops down or a tip: shown over the window it belongs to, never given the keys or a frame.</summary>
internal sealed class PopupForm : ShownForm
{
    private readonly Popup popup;
    private readonly AvaloniaWindows system;

    public PopupForm(AvaloniaWindows system, ShownWindow window, Pixels pixels, WindowForm holder) : base(window, pixels)
    {
        (this.system, Holder) = (system, holder);
        popup = new Popup
        {
            Child = Face, PlacementTarget = holder.Face, Placement = PlacementMode.AnchorAndGravity, PlacementAnchor = PopupAnchor.TopLeft, PlacementGravity = PopupGravity.BottomRight,
            PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.None, IsLightDismissEnabled = false, Topmost = true,
        };
    }

    public WindowForm Holder { get; }

    public override bool IsShown => popup.IsOpen;

    public override void Put(ShownWindow now)
    {
        bool opens = popup.IsOpen != now.IsShown;
        (Face.Width, Face.Height) = (now.Place.Width, now.Place.Height);
        (popup.HorizontalOffset, popup.VerticalOffset) = (now.Place.Left - Holder.Place.Left, now.Place.Top - Holder.Place.Top);
        popup.IsOpen = now.IsShown;
        if (opens && ReaderWatch.It.IsThere)
        {
            Holder.ThingsChanged();
        }
        Heard.Scaled(now.Handle, (float)(TopLevel.GetTopLevel(Face)?.RenderScaling ?? Holder.Scale));
    }

    public override void End()
    {
        popup.IsOpen = false;
        Holder.ThingsChanged();
    }
}

/// <summary>A window with a place of its own on the screen, in the system's frame or in none.</summary>
internal sealed class WindowForm : ShownForm
{
    /// <summary>How often a window the program placed is looked at until it stands still, and how many times at most.</summary>
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(40);

    private const int MostLooks = 8;

    /// <summary>How long after a window is shown the system may still be giving it its frame, which moves what is in it.</summary>
    private static readonly TimeSpan ToFrame = TimeSpan.FromSeconds(1);

    /// <summary>How far in a frame the client area begins, in the system's units of place, as the last window with one had it.</summary>
    private static PixelVector inFrame;

    private readonly AvaloniaWindows system;
    private readonly WindowForm? owner;
    private readonly Shell shell;
    private readonly DispatcherTimer settling;

    /// <summary>Runs while the person moves or sizes the window: no system says when they let go of its frame, so it is once it has stood still so long.</summary>
    private readonly DispatcherTimer moving;

    private static readonly TimeSpan ToRest = TimeSpan.FromMilliseconds(400);

    private ShownWindow now;
    private PixelPoint asked;

    /// <summary>The frame the window was placed by: another may have shown since that frames are other than that.</summary>
    private PixelVector guessed;

    /// <summary>Whether it has stood still once since it was shown: a busy start may take longer than <see cref="ToFrame"/> until anybody looks.</summary>
    private bool hasStood;

    /// <summary>Whether it had the screen to itself just now. A desktop puts its frame round it again after that, as round one that is shown, and may pass over where it is to go meanwhile:
    /// that is said once more.</summary>
    private bool comesBack;

    /// <summary>When its state last changed.</summary>
    private long stoodAt;

    /// <summary>Where the window stood before it began to move last (<see cref="moving"/>).</summary>
    private Rect rested;

    /// <summary>Where it stood as macOS began to have it grow into full screen, and when that was, until it is there.</summary>
    private (Rect Place, long At)? grewFrom;

    /// <summary>Where it stood large as the program had it be itself again, and when that was: a desktop that is slow to answer has it there still, which is no place of the program's.</summary>
    private (Rect Place, long At)? leaves;

    /// <summary>How long it may be on its way there. macOS says nothing of a window that never gets there.</summary>
    private static readonly TimeSpan ToGrow = TimeSpan.FromSeconds(5);

    private Rect seen;
    private int looks;
    private bool isFramed;
    private long shownAt;
    private bool ends;
    private bool puts;

    /// <summary>The window has other things in it, or a menu over it: who reads the screen finds both with the window.</summary>
    public void ThingsChanged() => (ControlAutomationPeer.FromElement(shell) as ShellPeer)?.ThingsChanged();

    /// <summary>What has the keys went elsewhere, in the window or in a menu open over it.</summary>
    public void KeysWent(ThingPeer? over) => (ControlAutomationPeer.FromElement(shell) as ShellPeer)?.Went(over);

    private sealed class Shell(Face face, Func<IEnumerable<Face>> open) : Window
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new ShellPeer(this, face, open);

        /// <summary>Styled as any window is, though it is of a class of its own.</summary>
        protected override Type StyleKeyOverride => typeof(Window);
    }

    public WindowForm(AvaloniaWindows system, ShownWindow window, Pixels pixels, WindowForm? owner) : base(window, pixels)
    {
        (this.system, this.owner, now) = (system, owner, window);
        shell = new Shell(Face, () => system.Over(this)) { Template = new FuncControlTemplate<Shell>((_, _) => new Panel { Children = { Face, Over } }), WindowStartupLocation = WindowStartupLocation.Manual, Background = Brushes.Transparent };
        settling = new DispatcherTimer(Look, DispatcherPriority.Background, (_, _) => Settle());
        settling.Stop();
        moving = new DispatcherTimer(ToRest, DispatcherPriority.Background, (_, _) => Rest());
        moving.Stop();
        (Face.Pressed, Face.Released) = (ComeForward, OwnedOver);
        shell.Resized += (_, _) => Moved();
        shell.PositionChanged += (_, _) => Moved();
        shell.ScalingChanged += (_, _) => Heard.Scaled(window.Handle, Scale);
        shell.Activated += (_, _) =>
        {
            Face.Focus();
            system.Stays();
            Heard.Activated(window.Handle, true);
        };
        shell.Deactivated += (_, _) =>
        {
            // One that goes takes the front with it, and the person nowhere: a splash screen's program is still theirs as its first form comes.
            if (now.IsShown && !ends)
            {
                system.Leaves();
            }
            Left();
        };
        shell.Opened += (_, _) => Heard.Scaled(window.Handle, Scale);
        if (window.IsMessage && OperatingSystem.IsMacOS())
        {
            shell.Opened += (_, _) => DispatcherTimer.RunOnce(TellMessage, ToMessage);
        }
        shell.Closing += (_, closing) =>
        {
            closing.Cancel = !ends;
            if (!ends)
            {
                Quitting.Stays(window.Handle);
                Heard.CloseAsked(window.Handle);
            }
        };
        shell.PropertyChanged += (_, changed) =>
        {
            if (changed.Property != Window.WindowStateProperty)
            {
                return;
            }
            comesBack = changed.GetOldValue<WindowState>() == WindowState.FullScreen && shell.WindowState == WindowState.Normal;
            stoodAt = Stopwatch.GetTimestamp();
            OwnedAlong(shell.WindowState != WindowState.Minimized);
            if (comesBack)
            {
                (isFramed, shownAt) = (now.Frame == ShownFrame.None, stoodAt);
            }
            if (!puts)
            {
                // A desktop may move and size a window before it says that it is large, which was no move of the person's: it goes back to where it was before that.
                Rect? from = shell.WindowState == WindowState.FullScreen && grewFrom is { } grew ? grew.Place : IsLarge(shell.WindowState) && moving.IsEnabled ? rested : null;
                if (changed.GetOldValue<WindowState>() == WindowState.Normal && from is { } place)
                {
                    now = now with { Place = place };
                    Heard.Placed(window.Handle, place, now.State);
                }
                grewFrom = null;
                Heard.Stands(window.Handle, shell.WindowState switch { WindowState.Minimized => ShownState.Minimized, WindowState.Normal => ShownState.Normal, _ => ShownState.Maximized });
            }
        };
    }

    public Window Window => shell;

    /// <summary>The window is about to grow until it has the screen to itself.</summary>
    public void Grows() => grewFrom = shell.WindowState == WindowState.Normal ? (now.Place, Stopwatch.GetTimestamp()) : null;

    /// <summary>What lies over all the program draws: the web pages it shows, each a view of the system's own.</summary>
    public Canvas Over { get; } = new();

    public bool IsActive => shell.IsActive;

    /// <summary>Whether it is a menu or a tip, which never has the keys itself.</summary>
    public bool IsQuiet => now.IsQuiet;

    public nint Handle => now.Handle;

    public bool IsOwned => owner is not null;

    public override bool IsShown => shell.IsVisible;

    public float Scale => (float)shell.RenderScaling;

    /// <summary>Where the program has it, as it was last told or told.</summary>
    public Rect Place => now.Place;

    public override void Put(ShownWindow asked)
    {
        (ShownWindow before, now, puts) = (now, asked, true);
        shell.Title = asked.Title;
        shell.WindowDecorations = asked.Frame == ShownFrame.None ? WindowDecorations.None : WindowDecorations.Full;
        // A desktop makes no window large, nor a large one itself again, that isn't to be sized.
        bool isLarge = asked.State == ShownState.Maximized || before.State == ShownState.Maximized;
        shell.CanResize = isLarge || IsSized;
        // Without a control box a frame has none of its buttons, whatever else the form says.
        (shell.CanMinimize, shell.CanMaximize) = (asked.CanMinimize && asked.CanClose, isLarge || (asked.CanMaximize && asked.CanClose && asked.Frame == ShownFrame.Sizable));
        X11Properties.SetNetWmWindowType(shell, asked.Frame != ShownFrame.None && !asked.CanMinimize && !asked.CanMaximize ? X11NetWmWindowType.Dialog : X11NetWmWindowType.Normal);
        if (asked.Frame != ShownFrame.None)
        {
            CloseButton.Give(shell, before.CanClose, asked.CanClose);
        }
        (shell.ShowInTaskbar, shell.Topmost) = (asked.IsListed, asked.IsTopmost);
        MacFront.Give(shell.TryGetPlatformHandle(), asked.IsEnabled);
        Limit(asked.Least, asked.Most);
        if (asked.Opacity < 1 || shell.Opacity < 1)
        {
            shell.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            shell.Opacity = asked.Opacity;
        }
        if (asked.IsSeenThrough || before.IsSeenThrough)
        {
            shell.TransparencyLevelHint = asked.IsSeenThrough || asked.Opacity < 1 ? [WindowTransparencyLevel.Transparent] : [WindowTransparencyLevel.None];
            if (!asked.IsSeenThrough)
            {
                cut.To(shell, null, 1, blends: true);
            }
        }
        if (asked.State == ShownState.Normal && (!shell.IsVisible || !Same(asked.Place, before.Place)))
        {
            GoTo(asked.Place);
        }
        else if (asked.State != before.State)
        {
            Begin();
        }
        leaves = asked.State != ShownState.Normal ? null : before.State == ShownState.Maximized && shell.IsVisible ? (before.Place, Stopwatch.GetTimestamp()) : leaves;
        // Alone on the screen by the system's hand it is large to the program, which knows of nothing else, and whose next word is not to take it out of that.
        bool isAlone = shell.WindowState == WindowState.FullScreen && asked.Frame == before.Frame;
        shell.WindowState = asked.State switch { ShownState.Minimized => WindowState.Minimized, ShownState.Maximized => isAlone ? WindowState.FullScreen : Large, _ => WindowState.Normal };
        if (asked.IsShown && !shell.IsVisible)
        {
            // Said as it comes: a desktop gives no keys to a window that says it wants none, and may take what is asked of it after that for a call for the person's eye.
            shell.ShowActivated = asked.IsAlone || (!asked.IsQuiet && !system.IsLeft);
            (isFramed, hasStood, shownAt) = (asked.Frame == ShownFrame.None, false, Stopwatch.GetTimestamp());
            if (owner is { shell.IsVisible: true })
            {
                shell.Show(owner.shell);
            }
            else
            {
                shell.Show();
            }
            if (asked.IsAlone)
            {
                ToFront();
            }
        }
        else if (!asked.IsShown && shell.IsVisible)
        {
            shell.Hide();
            settling.Stop();
            Quitting.Gone(now.Handle);
        }
        puts = false;
    }

    public override void Limit(Size least, Size most)
    {
        now = now with { Least = least, Most = most };
        (shell.MinWidth, shell.MinHeight) = (least.Width, least.Height);
        (shell.MaxWidth, shell.MaxHeight) = (Most(most.Width), Most(most.Height));

        static double Most(int most) => most == 0 ? double.PositiveInfinity : most;
    }

    /// <summary>Whether a person sizes it by its edges, or the program lets them by one of its own: a window without a frame has none on Linux whatever it says, and a Mac
    /// gives it some.</summary>
    private bool IsSized => now.Frame == ShownFrame.Sizable || (now.Frame == ShownFrame.None && OperatingSystem.IsLinux());

    /// <summary>One without a title bar covers the desktop's own bars as well, as Windows' does; a Mac keeps those to itself, but in a space of the window's own.</summary>
    private WindowState Large => now.Frame == ShownFrame.None && OperatingSystem.IsLinux() ? WindowState.FullScreen : WindowState.Maximized;

    private static bool Same(Rect one, Rect other) => (one.Left, one.Top, one.Right, one.Bottom) == (other.Left, other.Top, other.Right, other.Bottom);

    /// <summary>Puts the window where what the program draws of it stands at a place: its frame goes round that.</summary>
    private void GoTo(Rect place)
    {
        Begin();
        PixelPoint corner = new((int)Math.Round(place.Left * system.PlaceScale), (int)Math.Round(place.Top * system.PlaceScale));
        guessed = now.Frame == ShownFrame.None ? default : inFrame;
        shell.Position = asked = corner - guessed;
        (shell.Width, shell.Height) = (place.Width, place.Height);
        if (OperatingSystem.IsLinux() && shell.IsVisible)
        {
            // Sent now and not with the next frame: GNOME enlarges a window whose least size grows, and says so in between, which the program's own size would be lost to.
            shell.UpdateLayout();
        }
    }

    /// <summary>Whether it is still looked at until it stands still, by a timer.</summary>
    public bool IsSettling => settling.IsEnabled;

    /// <summary>The program changed the window: until it stands still, where it is on the way there is nobody's doing.</summary>
    private void Begin()
    {
        (looks, seen) = (0, default);
        settling.Stop();
        // One nobody sees stands nowhere: it is looked at once it shows.
        if (now.IsShown)
        {
            settling.Start();
        }
    }

    /// <summary>Looks whether the window stands where it was put. One that stands still elsewhere shows how large its frame is, which the
    /// system tells no sooner, and is put right once; else it is the system's place for it.</summary>
    private void Settle()
    {
        if (!shell.IsVisible)
        {
            settling.Stop();
            return;
        }
        Rect actual = Actual();
        bool isThere = Same(actual, now.Place);
        if (IsAwaited || (!isThere && leaves is { } left && Same(actual, left.Place) && Stopwatch.GetElapsedTime(left.At) < ToGrow))
        {
            Begin();
            return;
        }
        bool isStill = Same(actual, seen) || ++looks >= MostLooks;
        seen = actual;
        if (!isThere && !isStill)
        {
            return;
        }
        settling.Stop();
        shell.CanResize = now.State == ShownState.Maximized || IsSized;
        PixelVector frame = shell.PointToScreen(default) - asked;
        if (!isThere && IsBeingFramed && frame == default && inFrame != default)
        {
            // This desktop has frames, and hasn't put this one round the window yet: placed by none, it would stand lower by a title bar once that comes.
            Begin();
            return;
        }
        bool isFirst = !hasStood && !isFramed && now.State == ShownState.Normal;
        hasStood = true;
        bool isAgain = comesBack && now.State == ShownState.Normal;
        comesBack &= !isAgain;
        if (!isThere && isAgain)
        {
            GoTo(now.Place);
            return;
        }
        if (!isThere && (IsBeingFramed || isFirst) && frame != guessed && IsFrame(frame))
        {
            (isFramed, inFrame) = (true, frame);
            GoTo(now.Place);
            // A Mac moves what a window owns along with it.
            foreach (WindowForm owned in system.Forms.Where(form => form.owner == this && form.shell.IsVisible))
            {
                owned.GoTo(owned.now.Place);
            }
            return;
        }
        if (shell.WindowState != WindowState.Minimized)
        {
            // Said where it is where the program put it too: what was said on the way may have reached the program after that.
            now = now with { Place = actual };
            Heard.Placed(now.Handle, actual, now.State);
        }
    }

    private readonly WindowCut cut = new();

    /// <summary>What of the window is seen, in its picture's pixels. Where the screen blends no windows, what is seen in part stands on white and not on nothing, which is black.</summary>
    public void Cut(WindowCut.Part[] seen, double scale)
    {
        bool blends = shell.ActualTransparencyLevel == WindowTransparencyLevel.Transparent;
        Face.Ground = blends ? Brushes.Transparent : Brushes.White;
        cut.To(shell, seen, shell.RenderScaling / scale, blends);
    }

    /// <summary>Whether the system makes the window large, or itself again, and the program hasn't answered to it yet: where it is meanwhile is nobody's doing, and told of as a move it
    /// would be the place the program has it go back to.</summary>
    private bool IsAwaited => (IsLarge(shell.WindowState) != (now.State == ShownState.Maximized) && Stopwatch.GetElapsedTime(stoodAt) < ToFrame) || (grewFrom is { } grew && Stopwatch.GetElapsedTime(grew.At) < ToGrow);

    private static bool IsLarge(WindowState state) => state is WindowState.Maximized or WindowState.FullScreen;

    /// <summary>Whether a window so far from where it was asked to be may be so by its frame, of which there is a title bar's height at most. One farther off was moved, by the person or the
    /// desktop: taken for a frame, every window of the program's would be put as far off from then on.</summary>
    private bool IsFrame(PixelVector off)
    {
        const int Across = 32, Down = 96;
        return off.X >= 0 && off.Y >= 0 && off.X <= Across * system.PlaceScale && off.Y <= Down * system.PlaceScale;
    }

    private bool IsBeingFramed => !isFramed && now.State == ShownState.Normal && Stopwatch.GetElapsedTime(shownAt) < ToFrame;

    private Rect Actual()
    {
        PixelPoint corner = shell.PointToScreen(default);
        (int x, int y) = ((int)Math.Round(corner.X / system.PlaceScale), (int)Math.Round(corner.Y / system.PlaceScale));
        return new Rect(x, y, x + (int)Math.Round(shell.ClientSize.Width), y + (int)Math.Round(shell.ClientSize.Height));
    }

    /// <summary>The window is somewhere else: the system's doing or the person's, unless it is still on its way to where the program put it.</summary>
    private void Moved()
    {
        if (!shell.IsVisible || shell.WindowState == WindowState.Minimized || settling.IsEnabled)
        {
            return;
        }
        if (IsBeingFramed || IsAwaited)
        {
            Begin();
            return;
        }
        Tell();
    }

    private void Tell()
    {
        Rect place = Actual();
        if (shell.WindowState != WindowState.Minimized && !Same(place, now.Place))
        {
            if (shell.WindowState == WindowState.Normal)
            {
                if (!moving.IsEnabled)
                {
                    rested = now.Place;
                    Heard.Moves(now.Handle, true);
                }
                moving.Stop();
                moving.Start();
            }
            now = now with { Place = place };
            Heard.Placed(now.Handle, place, now.State);
        }
    }

    private void Rest()
    {
        if (moving.IsEnabled)
        {
            moving.Stop();
            Heard.Moves(now.Handle, false);
        }
    }

    public override void Call(bool does) => Attention.Call(shell.TryGetPlatformHandle(), does);

    public override void Front()
    {
        if (shell.IsActive)
        {
            // Said by no event then, and the program waits for the word.
            TakeKeys();
            Heard.Activated(now.Handle, true);
        }
        ToFront();
    }

    /// <summary>A box that closed took the keys along, though the form behind it was active all the while: what is typed would come to nobody until it is pressed. What has them
    /// in the window already, as a page does, keeps them.</summary>
    private void TakeKeys()
    {
        if (shell.FocusManager?.GetFocusedElement() is not Visual has || TopLevel.GetTopLevel(has) != shell)
        {
            Face.Focus();
        }
    }

    private void ToFront()
    {
        shell.Activate();
        if (PortalKeys.PressedAt is { } at)
        {
            Attention.Front(shell.TryGetPlatformHandle(), at);
        }
    }

    /// <summary>How long the keys may take to come back to a dialog from the form that waits for it.</summary>
    private static readonly TimeSpan ToDialog = TimeSpan.FromMilliseconds(50);

    /// <summary>How long VoiceOver takes to say a box's title and the button with the keys, which is all it says of one by itself: words told meanwhile are lost.</summary>
    private static readonly TimeSpan ToMessage = TimeSpan.FromSeconds(1);

    private void TellMessage()
    {
        // Its buttons have what it says as their help, for whoever wants it once more.
        if (!ends && Face.LastSaid?.All().FirstOrDefault(each => each is { Kind: SaidKinds.Button, Help.Length: > 0 }) is { } button)
        {
            Face.Peer.Announce(button.Help, isUrgent: false);
        }
    }

    /// <summary>The window lost the front. A dialog's form that is pressed takes it on a Linux desktop, and gives it back at once: the program hears nothing of that, as on Windows,
    /// where the dialog never loses it, and one that closes itself once it is left would be gone.</summary>
    private void Left()
    {
        if (owner is { now.IsEnabled: false })
        {
            DispatcherTimer.RunOnce(() =>
            {
                if (!shell.IsActive && !system.Forms.Any(form => form is { IsActive: true, now.IsEnabled: false }))
                {
                    Heard.Activated(now.Handle, false);
                }
            }, ToDialog);
            return;
        }
        Heard.Activated(now.Handle, false);
    }

    /// <summary>What the window owns goes and comes with it, as on Windows and on a Linux desktop, which a Mac leaves on the screen by itself.</summary>
    private void OwnedAlong(bool isShown)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }
        foreach (WindowForm owned in system.Forms.Where(form => form.owner == this && form.shell.IsVisible && form.shell.WindowState != WindowState.Minimized))
        {
            if (isShown)
            {
                MacFront.PutOver(owned.shell.TryGetPlatformHandle(), shell.TryGetPlatformHandle());
            }
            else
            {
                MacFront.TakeAway(owned.shell.TryGetPlatformHandle());
            }
            owned.OwnedAlong(isShown);
        }
    }

    /// <summary>What the window owns stands over it, as on Windows and on a Linux desktop: a dialog it waits for, a tool window. A Mac brings the window that was pressed in front of
    /// all others as the button goes up, before the program hears of that, so a dialog would stand behind it, unseen and with the keys; NSApplication's preventWindowOrdering as it
    /// goes down keeps macOS from none of it.</summary>
    private void OwnedOver()
    {
        if (OperatingSystem.IsMacOS())
        {
            foreach (WindowForm owned in system.Forms.Where(form => form.owner == this && form.IsShown).OrderBy(form => form.IsActive))
            {
                MacFront.PutOver(owned.shell.TryGetPlatformHandle(), shell.TryGetPlatformHandle());
                owned.OwnedOver();
            }
        }
    }

    /// <summary>A press with Command leaves a Mac's window behind and without the keys. The program takes Command for Control, with which a press brings a window forward on Windows:
    /// not a menu or a list, nor one that waits for its dialog.</summary>
    private void ComeForward()
    {
        if (OperatingSystem.IsMacOS() && !shell.IsActive && now is { IsQuiet: false, IsEnabled: true })
        {
            shell.Activate();
        }
    }

    public override void TakeAlong(int edge)
    {
        const int Edges = 9;
        ReadOnlySpan<WindowEdge?> edges = [null, WindowEdge.West, WindowEdge.East, WindowEdge.North, WindowEdge.NorthWest, WindowEdge.NorthEast, WindowEdge.South, WindowEdge.SouthWest, WindowEdge.SouthEast];
        if (Face.HeldPress is not { } press || edge is < 0 or >= Edges)
        {
            return;
        }
        if (edges[edge] is not { } side)
        {
            shell.BeginMoveDrag(press);
        }
        else if (OperatingSystem.IsMacOS())
        {
            Failures.Tell("a window the program lets a person size by an edge of its own keeps its size on macOS, which gives a program no such way");
        }
        else
        {
            shell.BeginResizeDrag(side, press);
        }
    }

    public override void Icon(byte[]? png)
    {
        if (png is not null)
        {
            shell.Icon = new WindowIcon(new MemoryStream(png));
        }
    }

    public override void End()
    {
        ends = true;
        Quitting.Gone(now.Handle);
        settling.Stop();
        moving.Stop();
        shell.Close();
    }
}
