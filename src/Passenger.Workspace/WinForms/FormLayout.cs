// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Layout/DefaultLayout.cs (LayoutDockedControls, GetVerticalDockedSize,
// GetHorizontalDockedSize, LayoutAnchoredControls, ComputeAnchoredBounds and UpdateAnchorInfo, as anchors are laid out
// where AnchorLayoutV2 is off).
namespace Passenger.Workspace.WinForms;

/// <summary>A form's controls laid out as Windows Forms' default layout lays out each holder's docked and anchored controls
/// once its code has run: each holder's controls docked from the back of its Controls to the front, each taking an edge of
/// what is left of its display rectangle, then each anchored control kept at the distances from its holder's edges it had
/// as the code left it, then each holder's own controls in turn.</summary>
public static class FormLayout
{
    /// <summary>Lays out a holder's controls and theirs, each control's bounds kept at the distances its anchors name from
    /// its holder's display rectangle at the size the code gave the holder.</summary>
    public static void Lay(LaidControl root)
    {
        Anchor(root);
        LayOut(root);
    }

    /// <summary>The distances each anchored control keeps from its holder's display rectangle, as its holder's code leaves them
    /// (the layout's UpdateAnchorInfo, which each holder's ResumeLayout runs for each of its controls).</summary>
    private static void Anchor(LaidControl holder)
    {
        if (holder.Display?.Invoke((holder.Bounds.Width, holder.Bounds.Height)) is { } display)
        {
            foreach (LaidControl control in holder.Children.Where(c => c.NeedsAnchoring))
            {
                (int x, int y, int width, int height) = control.Bounds;
                int left = x - display.X;
                int top = y - display.Y;
                int right = x + width - display.X;
                int bottom = y + height - display.Y;
                if (control.AnchoredTo("Right"))
                {
                    right -= display.Width;
                    left -= control.AnchoredTo("Left") ? 0 : display.Width;
                }
                else if (!control.AnchoredTo("Left"))
                {
                    right -= display.Width / 2;
                    left -= display.Width / 2;
                }
                if (control.AnchoredTo("Bottom"))
                {
                    bottom -= display.Height;
                    top -= control.AnchoredTo("Top") ? 0 : display.Height;
                }
                else if (!control.AnchoredTo("Top"))
                {
                    bottom -= display.Height / 2;
                    top -= display.Height / 2;
                }
                control.Distances = (left, top, right, bottom);
            }
        }
        foreach (LaidControl control in holder.Children)
        {
            Anchor(control);
        }
    }

    /// <summary>A holder's docked controls, then its anchored ones, then each of its controls' own.</summary>
    private static void LayOut(LaidControl holder)
    {
        if (holder.Display?.Invoke((holder.Bounds.Width, holder.Bounds.Height)) is { } display)
        {
            Dock(holder, display);
            foreach (LaidControl control in Enumerable.Reverse(holder.Children).Where(c => c.NeedsAnchoring))
            {
                (int left, int top, int right, int bottom) = control.Distances;
                (left, top, right, bottom) = (left + display.X, top + display.Y, right + display.X, bottom + display.Y);
                if (control.AnchoredTo("Right"))
                {
                    right += display.Width;
                    left += control.AnchoredTo("Left") ? 0 : display.Width;
                }
                else if (!control.AnchoredTo("Left"))
                {
                    right += display.Width / 2;
                    left += display.Width / 2;
                }
                if (control.AnchoredTo("Bottom"))
                {
                    bottom += display.Height;
                    top += control.AnchoredTo("Top") ? 0 : display.Height;
                }
                else if (!control.AnchoredTo("Top"))
                {
                    bottom += display.Height / 2;
                    top += display.Height / 2;
                }
                control.SetBounds(left, top, Math.Max(right, left) - left, Math.Max(bottom, top) - top);
            }
        }
        foreach (LaidControl control in holder.Children)
        {
            LayOut(control);
        }
    }

    /// <summary>A holder's docked controls from the back of its Controls to the front, each given an edge of what the ones
    /// before it left of the display rectangle, at the size it took of it.</summary>
    private static void Dock(LaidControl holder, (int X, int Y, int Width, int Height) display)
    {
        (int x, int y, int width, int height) = display;
        foreach (LaidControl control in Enumerable.Reverse(holder.Children))
        {
            switch (control.Dock)
            {
                case "Top":
                    control.SetBounds(x, y, width, control.Bounds.Height);
                    y += control.Bounds.Height;
                    height -= control.Bounds.Height;
                    break;
                case "Bottom":
                    control.SetBounds(x, y + height - control.Bounds.Height, width, control.Bounds.Height);
                    height -= control.Bounds.Height;
                    break;
                case "Left":
                    control.SetBounds(x, y, control.Bounds.Width, height);
                    x += control.Bounds.Width;
                    width -= control.Bounds.Width;
                    break;
                case "Right":
                    control.SetBounds(x + width - control.Bounds.Width, y, control.Bounds.Width, height);
                    width -= control.Bounds.Width;
                    break;
                case "Fill":
                    control.SetBounds(x, y, width, height);
                    break;
            }
        }
    }
}

/// <summary>A control as the layout reads it: its bounds in its holder's client area, its Dock and Anchor as Windows Forms
/// writes them ("Top", "Top, Left"), the size it takes of a size it is given (its least and most, a height its font fixes),
/// a holder's display rectangle for a size (none where Windows Forms' default layout does not lay out its controls), and
/// the controls it holds in its Controls' order, the front first.</summary>
public sealed class LaidControl(string name, (int X, int Y, int Width, int Height) bounds)
{
    public string Name { get; } = name;

    public (int X, int Y, int Width, int Height) Bounds { get; private set; } = bounds;

    public string Dock { get; init; } = "None";

    /// <summary>Its anchors as Windows Forms writes them, in any order ("Top, Left", "None").</summary>
    public string Anchor { get; init; } = "Top, Left";

    public Func<(int Width, int Height), (int Width, int Height)> Fit { get; init; } = size => size;

    public Func<(int Width, int Height), (int X, int Y, int Width, int Height)>? Display { get; init; }

    public List<LaidControl> Children { get; } = [];

    /// <summary>Its distances from its holder's display rectangle's edges, as its anchors keep them.</summary>
    internal (int Left, int Top, int Right, int Bottom) Distances { get; set; }

    internal bool NeedsAnchoring => Dock == "None" && !(AnchoredTo("Top") && AnchoredTo("Left") && !AnchoredTo("Bottom") && !AnchoredTo("Right"));

    internal bool AnchoredTo(string edge) => Anchor.Split(',', StringSplitOptions.TrimEntries).Contains(edge, StringComparer.Ordinal);

    /// <summary>Gives it bounds, at the size it takes of them, none less than nothing as Windows sizes a window.</summary>
    internal void SetBounds(int x, int y, int width, int height)
    {
        (int fitWidth, int fitHeight) = Fit((width, height));
        Bounds = (x, y, Math.Max(fitWidth, 0), Math.Max(fitHeight, 0));
    }
}
