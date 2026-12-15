using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What the system does with a message a window leaves to it (DefWindowProc).</summary>
internal static unsafe class DefaultProcedure
{
    private const uint CloseCommand = 0xF060, CommandMask = 0xFFF0;

    /// <summary>WM_NCHITTEST's client area, WM_MOUSEACTIVATE's yes.</summary>
    private const int InClient = 1, Activates = 1;

    public static nint Answer(Window window, uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.NcCreate:
                return 1;
            case Wm.NcCalcSize:
                *(Rect*)l = Frames.Inner(*(Rect*)l, window.Style, window.ExtendedStyle);
                return 0;
            case Wm.SetText:
                window.Text = l == 0 ? string.Empty : new string((char*)l);
                window.FrameWaits |= window.IsShown && window.Has(Style.Caption);
                return 1;
            case Wm.GetText:
                return Strings.Put(window.Text, (char*)l, (int)w);
            case Wm.GetTextLength:
                return window.Text.Length;
            case Wm.SetRedraw:
                // As Windows does it: a window whose changes are not drawn is one not visible, its style alone saying so.
                window.Style = w != 0 ? window.Style | Style.Visible : window.Style & ~Style.Visible;
                return 0;
            case Wm.WindowPosChanging:
                Placing* changing = (Placing*)l;
                if ((changing->Flags & Place.NoSize) == 0 && WindowKeeper.IsHeldToLimits(window))
                {
                    WindowKeeper.Limit(window, ref changing->Width, ref changing->Height);
                }
                return 0;
            case Wm.WindowPosChanged:
                Placed(window, ((Placing*)l)->Flags);
                return 0;
            case Wm.Paint:
                Painting painting;
                PaintCalls.BeginPaint(window.Handle, &painting);
                PaintCalls.EndPaint(window.Handle, &painting);
                return 0;
            case Wm.EraseBackground or Wm.IconEraseBackground:
                return Erase(window, w);
            case Wm.NcPaint:
                Frames.Draw(window);
                return 0;
            case Wm.NcActivate:
                window.FrameWaits |= window.IsVisible;
                return 1;
            case Wm.Activate:
                if ((w & 0xFFFF) != 0 && !window.Has(Style.Minimize))
                {
                    Desk.FocusOn(window.Handle);
                }
                return 0;
            case Wm.Print:
                return Print(window, w, (uint)l);
            case Wm.SystemCommand when ((uint)w & CommandMask) == CloseCommand:
                return Desk.Send(window, Wm.Close);
            case Wm.Close:
                WindowKeeper.Destroy(window);
                return 0;
            case Wm.ColorEdit or Wm.ColorListBox:
                return Colors(w, SystemColor.Window);
            case Wm.ColorButton or Wm.ColorDialog or Wm.ColorScrollBar or Wm.ColorStatic:
                return Colors(w, SystemColor.ButtonFace);
            case Wm.NcHitTest:
                return InClient;
            case Wm.MouseActivate:
                return Activates;
            default:
                return 0;
        }
    }

    /// <summary>Where a window went and what size it is now, said as messages of their own.</summary>
    private static void Placed(Window window, uint flags)
    {
        if ((flags & Place.NoClientMove) == 0)
        {
            Desk.Send(window, Wm.Move, 0, WindowKeeper.Pair(window.Bounds.Left + window.Client.Left, window.Bounds.Top + window.Client.Top));
        }
        if ((flags & Place.NoClientSize) == 0)
        {
            Desk.Send(window, Wm.Size, SizedAs(window), WindowKeeper.Pair(window.Client.Width, window.Client.Height));
        }
    }

    /// <summary>How a window stands, as WM_SIZE says it: at its own size, as an icon, or over the whole screen.</summary>
    public static nint SizedAs(Window window)
    {
        const int Restored = 0, Minimized = 1, Maximized = 2;
        return window.Has(Style.Minimize) ? Minimized : window.Has(Style.Maximize) ? Maximized : Restored;
    }

    private static nint Erase(Window window, nint context)
    {
        if (DeviceContext.Of(context) is not { } held || SystemColors.BrushOf(window.Class.Background) is not { } brush)
        {
            return 0;
        }
        held.Fill(new Rect(0, 0, window.Client.Width, window.Client.Height), brush);
        return 1;
    }

    /// <summary>The colors a control is drawn in where its holder names none, and the brush of its ground.</summary>
    private static nint Colors(nint context, int ground)
    {
        if (DeviceContext.Of(context) is { State: { } state })
        {
            (state.TextColor, state.BackColor) = (SystemColors.Of(SystemColor.WindowText), SystemColors.Of(ground));
        }
        return SystemColors.Brush(ground);
    }

    /// <summary>WM_PRINT: a window's frame, ground, client area and children drawn on a device context of another's.</summary>
    public static nint Print(Window window, nint context, uint parts, ControlEdge? edge = null)
    {
        if (DeviceContext.Of(context) is not { } held || ((parts & PrintPart.CheckVisible) != 0 && !window.IsShown))
        {
            return 0;
        }
        if ((parts & PrintPart.Frame) != 0)
        {
            Frames.Draw(window, held, edge);
        }
        int saved = held.Save();
        Shift(held, window.Client.Left, window.Client.Top);
        held.ClipTo(new Rect(0, 0, window.Client.Width, window.Client.Height));
        if ((parts & PrintPart.Background) != 0)
        {
            Desk.Send(window, Wm.EraseBackground, context);
        }
        if ((parts & PrintPart.Client) != 0)
        {
            Desk.Send(window, Wm.PrintClient, context, (nint)parts);
        }
        if ((parts & PrintPart.Children) != 0)
        {
            foreach (Window child in window.Children.AsEnumerable().Reverse().Where(child => child.IsVisible).ToArray())
            {
                int each = held.Save();
                Shift(held, child.Bounds.Left, child.Bounds.Top);
                Desk.Send(child, Wm.Print, context, (nint)parts);
                held.Restore(each);
            }
        }
        held.Restore(saved);
        return 0;

        static void Shift(DeviceContext context, int x, int y) => context.State.Viewport = new Point(context.State.Viewport.X + x, context.State.Viewport.Y + y);
    }
}
