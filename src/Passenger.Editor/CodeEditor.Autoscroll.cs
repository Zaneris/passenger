using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Passenger.Editor;

/// <summary>Autoscroll: a plain middle press on the text, where <see cref="MiddleClickScrolls"/>, marks where it was made
/// and scrolls the text toward the pointer frame by frame (<see cref="AutoscrollSpeed"/>), through the one scroll every
/// other way takes. The window's input is heard while it lasts: any press ends it and is taken, a key ends it (Escape
/// taken, any other going on to do what it does), and so do the keys leaving the editor or its window; a press held and
/// dragged past the still zone ends with its release.</summary>
public sealed partial class CodeEditor
{
    /// <summary>The longest time one frame scrolls for, so a frame that came late does not leap.</summary>
    private static readonly TimeSpan LongestStep = TimeSpan.FromMilliseconds(100);

    /// <summary>The arrows' and the ring's size round the press.</summary>
    private const double MarkRadius = 12;

    private static Cursor? allWays;

    /// <summary>The mark's arrows, made once for every editor at the first autoscroll.</summary>
    private static StreamGeometry? upDown;
    private static StreamGeometry? leftRight;

    private bool middleClickScrolls;
    private Autoscrolling? autoscroll;

    /// <summary>The window and button of the press that ended autoscroll, until its release is taken.</summary>
    private (TopLevel Top, MouseButton Button)? endingPress;

    private static Cursor AllWaysCursor => allWays ??= new Cursor(StandardCursorType.SizeAll);

    /// <summary>Whether a middle press on the text with no modifier held autoscrolls, rather than running what the keymap
    /// gives its gesture; one held with a modifier runs the keymap's either way.</summary>
    public bool MiddleClickScrolls
    {
        get => middleClickScrolls;
        set
        {
            middleClickScrolls = value;
            if (!value)
            {
                EndAutoscroll();
            }
        }
    }

    /// <summary>Whether autoscroll is under way.</summary>
    public bool Autoscrolls => autoscroll is not null;

    /// <summary>Whether a press starts autoscroll: a plain middle one on the text, where the editor autoscrolls.</summary>
    private bool StartsAutoscroll(MouseShortcut gesture, Point at) =>
        middleClickScrolls && gesture.Button == MouseButton.Middle && gesture.Modifiers == KeyModifiers.None && at.X >= GutterWidth;

    private void BeginAutoscroll(Point origin, IPointer pointer)
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }
        hoverTimer.Stop();
        EndHover();
        autoscroll = new Autoscrolling(origin, top);
        top.AddHandler(PointerMovedEvent, AutoscrollMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(PointerPressedEvent, AutoscrollPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(PointerReleasedEvent, AutoscrollReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(KeyDownEvent, AutoscrollKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (top is WindowBase window)
        {
            window.Deactivated += AutoscrollLeft;
        }
        pointer.Capture(this);
        Cursor = AllWaysCursor;
        RedrawOverlay();
    }

    private void EndAutoscroll()
    {
        if (autoscroll is not { } ended)
        {
            return;
        }
        autoscroll = null;
        ended.Top.RemoveHandler(PointerMovedEvent, AutoscrollMoved);
        ended.Top.RemoveHandler(PointerPressedEvent, AutoscrollPressed);
        ended.Top.RemoveHandler(PointerReleasedEvent, AutoscrollReleased);
        ended.Top.RemoveHandler(KeyDownEvent, AutoscrollKey);
        if (ended.Top is WindowBase window)
        {
            window.Deactivated -= AutoscrollLeft;
        }
        Cursor = IbeamCursor;
        RedrawOverlay();
    }

    private void AutoscrollLeft(object? sender, EventArgs e) => EndAutoscroll();

    /// <summary>The pointer followed wherever it is in the window, the move taken, so nothing under it hovers meanwhile.</summary>
    private void AutoscrollMoved(object? sender, PointerEventArgs e)
    {
        if (autoscroll is not { } on)
        {
            return;
        }
        e.Handled = true;
        on.Pointer = e.GetPosition(this);
        bool scrolls = on.Speed != default;
        // Held out of the still zone, where it scrolls, the press is a drag its release ends.
        on.Dragged |= scrolls && e.Properties.IsMiddleButtonPressed;
        if (scrolls && on.SteppedAt is null)
        {
            RequestFrame();
        }
    }

    /// <summary>A press ending it, taken with its release, so nothing under the pointer acts on either (a menu on a right
    /// button's release), nor on the tap they make, which the window holds.</summary>
    private void AutoscrollPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (autoscroll is not { } on)
        {
            return;
        }
        EndAutoscroll();
        // Taps follow the pointer's capture, whatever handled the press and release.
        e.Pointer.Capture(on.Top);
        endingPress = (on.Top, MouseShortcut.Of(e).Button);
        on.Top.AddHandler(PointerReleasedEvent, EndingPressReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>The release of the press that ended it, taken; the next release lets go of the hold either way.</summary>
    private void EndingPressReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (endingPress is { } pressed)
        {
            e.Handled |= e.InitialPressMouseButton == pressed.Button;
        }
        ForgetEndingPress();
    }

    private void ForgetEndingPress()
    {
        endingPress?.Top.RemoveHandler(PointerReleasedEvent, EndingPressReleased);
        endingPress = null;
    }

    /// <summary>The release of the press that began it: it ends a drag, and leaves a click scrolling until what ends it.</summary>
    private void AutoscrollReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (autoscroll is not { } on || e.InitialPressMouseButton != MouseButton.Middle)
        {
            return;
        }
        e.Handled = true;
        e.Pointer.Capture(null);
        if (on.Dragged)
        {
            EndAutoscroll();
        }
    }

    private void AutoscrollKey(object? sender, KeyEventArgs e)
    {
        EndAutoscroll();
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
        }
    }

    /// <summary>The text moved for the time since the frame before, and the next frame asked for while it can move on; at
    /// rest in the still zone, or held at the text's edge, no frame comes until the pointer moves.</summary>
    private void StepAutoscroll()
    {
        if (autoscroll is not { } on)
        {
            return;
        }
        Vector speed = on.Speed;
        if (speed == default)
        {
            on.SteppedAt = null;
            return;
        }
        long now = Stopwatch.GetTimestamp();
        TimeSpan step = on.SteppedAt is { } then ? Stopwatch.GetElapsedTime(then, now) : TimeSpan.Zero;
        on.SteppedAt = now;
        Vector was = scroll;
        ScrollTo(scroll + (speed * Math.Min(step.TotalSeconds, LongestStep.TotalSeconds)));
        if (step > TimeSpan.Zero && scroll == was)
        {
            on.SteppedAt = null;
            return;
        }
        RequestFrame();
    }

    /// <summary>The mark where the press was: a ring with an arrow each way the text can scroll.</summary>
    private void DrawAutoscrollMark(DrawingContext context)
    {
        if (autoscroll is not { } on)
        {
            return;
        }
        upDown ??= Arrows(vertical: true);
        leftRight ??= Arrows(vertical: false);
        using (context.PushTransform(Matrix.CreateTranslation(on.Origin.X, on.Origin.Y)))
        {
            context.DrawEllipse(palette.Background, palette.PenOf(palette.PopupBorder, 1), default, MarkRadius, MarkRadius);
            context.DrawEllipse(palette.Text, null, default, 1.5, 1.5);
            context.DrawGeometry(palette.Text, null, upDown);
            if (MaxScrollX > 0)
            {
                context.DrawGeometry(palette.Text, null, leftRight);
            }
        }
    }

    /// <summary>Two arrows inside the mark's ring, pointing away from its centre up and down, or left and right.</summary>
    private static StreamGeometry Arrows(bool vertical)
    {
        StreamGeometry arrows = new();
        using StreamGeometryContext draw = arrows.Open();
        foreach (double way in (double[])[-1, 1])
        {
            draw.BeginFigure(Of((MarkRadius - 3) * way, 0), isFilled: true);
            draw.LineTo(Of((MarkRadius - 7) * way, -3.5));
            draw.LineTo(Of((MarkRadius - 7) * way, 3.5));
            draw.EndFigure(isClosed: true);
        }
        return arrows;

        Point Of(double along, double across) => vertical ? new Point(across, along) : new Point(along, across);
    }

    /// <summary>Autoscroll under way: where it began and the pointer is, in the editor; whether the press was dragged past
    /// the still zone; and when the text last moved, null while no frame is asked for.</summary>
    private sealed class Autoscrolling(Point origin, TopLevel top)
    {
        public Point Origin { get; } = origin;

        public TopLevel Top { get; } = top;

        public Point Pointer { get; set; } = origin;

        public bool Dragged { get; set; }

        public long? SteppedAt { get; set; }

        public Vector Speed => new(AutoscrollSpeed.Of(Pointer.X - Origin.X), AutoscrollSpeed.Of(Pointer.Y - Origin.Y));
    }
}
