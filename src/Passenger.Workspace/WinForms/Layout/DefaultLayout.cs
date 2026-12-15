// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Layout/DefaultLayout.cs (InitLayoutCore, TryCalculatePreferredSize without
// measuring, LayoutDockedControls, GetVerticalDockedSize, GetHorizontalDockedSize, xGetDockedSize, LayoutAnchoredControls,
// ComputeAnchoredBounds, ComputeAnchoredBoundsV2, UpdateAnchorInfo, UpdateAnchorsIteratively, UpdateAnchorInfoV2,
// LayoutAutoSizedControls, GetGrowthBounds, GetGrowthDirection, ApplyCachedBounds, SetDock and SetAnchor).
namespace Passenger.Workspace.WinForms.Layout;

/// <summary>Windows Forms' default layout of a holder's controls: those docked taking the edges of its display rectangle from
/// the back of its Controls to the front, those anchored kept at the distances they had from its edges, those AutoSize sized
/// to what they want. Where the second anchor layout is on, each control's distances are its place and its room to the
/// display rectangle's far edges, taken once its holder's layout first resumes and again only as its size or holder changes.</summary>
internal static class DefaultLayout
{
    /// <summary>A control's anchor distances taken as its bounds are given or its holder's layout resumes; nothing for a holder
    /// of another layout.</summary>
    public static void InitLayout(LayoutControl element, BoundsSpecified specified)
    {
        if (specified != BoundsSpecified.None && element.Parent?.DisplayRectangle is not null
            && (element.Layout.NeedsAnchorLayout || (element.AnchorLayoutV2 && element.ChildControlsNeedAnchorLayout)))
        {
            UpdateAnchorInfo(element);
        }
    }

    /// <summary>A holder's controls laid out: docked, then anchored, then AutoSize ones at what they want, then each given
    /// the bounds so found.</summary>
    public static void Layout(LayoutControl container)
    {
        if (container.DisplayRectangle is null || container.Controls.Count == 0)
        {
            return;
        }
        Dictionary<LayoutControl, LayoutRectangle> cached = [];
        LayoutDockedControls(container);
        for (int i = container.Controls.Count - 1; i >= 0; i--)
        {
            LayoutControl element = container.Controls[i];
            if (element.Layout.NeedsAnchorLayout && element.AnchorInfo is not null)
            {
                SetCachedBounds(cached, element, element.AnchorLayoutV2 ? ComputeAnchoredBoundsV2(element, container.DisplayRectangle!.Value, cached)
                    : ComputeAnchoredBounds(element, container.DisplayRectangle!.Value));
            }
        }
        LayoutAutoSizedControls(container, cached);
        foreach ((LayoutControl element, LayoutRectangle bounds) in cached)
        {
            element.SetBoundsCore(bounds, BoundsSpecified.None);
        }
    }

    private static void LayoutDockedControls(LayoutControl container)
    {
        LayoutRectangle remaining = container.DisplayRectangle!.Value;
        for (int i = container.Controls.Count - 1; i >= 0; i--)
        {
            LayoutControl element = container.Controls[i];
            switch (element.Layout.Dock)
            {
                case DockStyle.Top:
                {
                    (int width, int height) = DockedSize(element, (remaining.Width, 1));
                    element.SetBoundsCore(new LayoutRectangle(remaining.X, remaining.Y, remaining.Width, height), BoundsSpecified.None);
                    remaining = remaining with { Y = remaining.Y + element.Bounds.Height, Height = remaining.Height - element.Bounds.Height };
                    break;
                }
                case DockStyle.Bottom:
                {
                    (int width, int height) = DockedSize(element, (remaining.Width, 1));
                    element.SetBoundsCore(new LayoutRectangle(remaining.X, remaining.Bottom - height, remaining.Width, height), BoundsSpecified.None);
                    remaining = remaining with { Height = remaining.Height - element.Bounds.Height };
                    break;
                }
                case DockStyle.Left:
                {
                    (int width, int height) = DockedSize(element, (1, remaining.Height));
                    element.SetBoundsCore(new LayoutRectangle(remaining.X, remaining.Y, width, remaining.Height), BoundsSpecified.None);
                    remaining = remaining with { X = remaining.X + element.Bounds.Width, Width = remaining.Width - element.Bounds.Width };
                    break;
                }
                case DockStyle.Right:
                {
                    (int width, int height) = DockedSize(element, (1, remaining.Height));
                    element.SetBoundsCore(new LayoutRectangle(remaining.Right - width, remaining.Y, width, remaining.Height), BoundsSpecified.None);
                    remaining = remaining with { Width = remaining.Width - element.Bounds.Width };
                    break;
                }
                case DockStyle.Fill:
                    element.SetBoundsCore(remaining, BoundsSpecified.None);
                    break;
            }
        }
    }

    /// <summary>An AutoSize control's size at what it wants within a room, else the one it has.</summary>
    private static (int Width, int Height) DockedSize(LayoutControl element, (int Width, int Height) room) =>
        element.AutoSize && element.PreferredSize(room) is { } wanted ? wanted : (element.Bounds.Width, element.Bounds.Height);

    /// <summary>Each anchored AutoSize control its holder sizes, at the size it wants within the room its anchors to two
    /// opposite edges give it, growing towards the edges it is anchored to alone.</summary>
    private static void LayoutAutoSizedControls(LayoutControl container, Dictionary<LayoutControl, LayoutRectangle> cached)
    {
        for (int i = container.Controls.Count - 1; i >= 0; i--)
        {
            LayoutControl element = container.Controls[i];
            if (!element.Layout.AutoSizedAndAnchored)
            {
                continue;
            }
            LayoutRectangle bounds = Cached(cached, element);
            AnchorStyles anchor = element.Layout.Anchor;
            (int Width, int Height) room = (
                anchor.HasFlag(AnchorStyles.Left | AnchorStyles.Right) ? bounds.Width : int.MaxValue,
                anchor.HasFlag(AnchorStyles.Top | AnchorStyles.Bottom) ? bounds.Height : int.MaxValue);
            if (element.PreferredSize(room) is not { } wanted)
            {
                continue;
            }
            LayoutRectangle grown = bounds;
            if (element.Layout.AutoSize == AutoSizeMode.GrowAndShrink)
            {
                grown = GrowthBounds(element, bounds, wanted);
            }
            else if (bounds.Width < wanted.Width || bounds.Height < wanted.Height)
            {
                grown = GrowthBounds(element, bounds, (Math.Max(bounds.Width, wanted.Width), Math.Max(bounds.Height, wanted.Height)));
            }
            SetCachedBounds(cached, element, grown);
        }
    }

    /// <summary>Bounds grown to a size, to the left where anchored to the right alone, upward where to the bottom alone.</summary>
    private static LayoutRectangle GrowthBounds(LayoutControl element, LayoutRectangle bounds, (int Width, int Height) size)
    {
        AnchorStyles anchor = element.Layout.Anchor;
        bool left = anchor.HasFlag(AnchorStyles.Right) && !anchor.HasFlag(AnchorStyles.Left);
        bool up = anchor.HasFlag(AnchorStyles.Bottom) && !anchor.HasFlag(AnchorStyles.Top);
        return new LayoutRectangle(left ? bounds.X - (size.Width - bounds.Width) : bounds.X, up ? bounds.Y - (size.Height - bounds.Height) : bounds.Y, size.Width, size.Height);
    }

    private static LayoutRectangle Cached(Dictionary<LayoutControl, LayoutRectangle> cached, LayoutControl element) =>
        cached.TryGetValue(element, out LayoutRectangle bounds) ? bounds : element.Bounds;

    private static void SetCachedBounds(Dictionary<LayoutControl, LayoutRectangle> cached, LayoutControl element, LayoutRectangle bounds)
    {
        if (bounds != Cached(cached, element))
        {
            cached[element] = bounds;
        }
    }

    private static LayoutRectangle ComputeAnchoredBounds(LayoutControl element, LayoutRectangle display)
    {
        AnchorInfo layout = element.AnchorInfo!.Value;
        (int left, int top, int right, int bottom) = (layout.Left + display.X, layout.Top + display.Y, layout.Right + display.X, layout.Bottom + display.Y);
        AnchorStyles anchor = element.Layout.Anchor;
        if (anchor.HasFlag(AnchorStyles.Right))
        {
            right += display.Width;
            left += anchor.HasFlag(AnchorStyles.Left) ? 0 : display.Width;
        }
        else if (!anchor.HasFlag(AnchorStyles.Left))
        {
            right += display.Width / 2;
            left += display.Width / 2;
        }
        if (anchor.HasFlag(AnchorStyles.Bottom))
        {
            bottom += display.Height;
            top += anchor.HasFlag(AnchorStyles.Top) ? 0 : display.Height;
        }
        else if (!anchor.HasFlag(AnchorStyles.Top))
        {
            bottom += display.Height / 2;
            top += display.Height / 2;
        }
        return new LayoutRectangle(left, top, Math.Max(right, left) - left, Math.Max(bottom, top) - top);
    }

    private static LayoutRectangle ComputeAnchoredBoundsV2(LayoutControl element, LayoutRectangle display, Dictionary<LayoutControl, LayoutRectangle> cached)
    {
        LayoutRectangle bounds = Cached(cached, element);
        if (display.IsEmpty || element.AnchorInfo is not { } info)
        {
            return bounds;
        }
        (int left, int right, int width) = AlongV2(element.Layout.Anchor, AnchorStyles.Left, AnchorStyles.Right, display.Width, info.Left, info.Right, bounds.Width);
        (int top, int bottom, int height) = AlongV2(element.Layout.Anchor, AnchorStyles.Top, AnchorStyles.Bottom, display.Height, info.Top, info.Bottom, bounds.Height);
        element.AnchorInfo = new AnchorInfo(left, top, right, bottom);
        return new LayoutRectangle(left, top, width, height);
    }

    /// <summary>One way across a control anchored by the second layout: stretched between the two edges it is anchored to, kept
    /// from the one it is anchored to alone, else its room shared evenly.</summary>
    private static (int Near, int Far, int Length) AlongV2(AnchorStyles anchor, AnchorStyles near, AnchorStyles far, int room, int fromNear, int fromFar, int length)
    {
        if (anchor.HasFlag(near))
        {
            return (fromNear, fromFar, anchor.HasFlag(far) ? room - (fromFar + fromNear) : length);
        }
        if (anchor.HasFlag(far))
        {
            return (room - length - fromFar, fromFar, length);
        }
        int growOrShrink = (room - (fromNear + fromFar + length)) / 2;
        return (fromNear + growOrShrink, fromFar + growOrShrink, length);
    }

    private static void UpdateAnchorInfo(LayoutControl element)
    {
        if (element.Parent?.DisplayRectangle is not { } display)
        {
            return;
        }
        if (element.AnchorLayoutV2)
        {
            UpdateAnchorsIteratively(element);
            return;
        }
        LayoutRectangle bounds = element.Bounds;
        (int left, int top, int right, int bottom) = (bounds.X - display.X, bounds.Y - display.Y, bounds.Right - display.X, bounds.Bottom - display.Y);
        AnchorStyles anchor = element.Layout.Anchor;
        if (anchor.HasFlag(AnchorStyles.Right))
        {
            right -= display.Width;
            left -= anchor.HasFlag(AnchorStyles.Left) ? 0 : display.Width;
        }
        else if (!anchor.HasFlag(AnchorStyles.Left))
        {
            right -= display.Width / 2;
            left -= display.Width / 2;
        }
        if (anchor.HasFlag(AnchorStyles.Bottom))
        {
            bottom -= display.Height;
            top -= anchor.HasFlag(AnchorStyles.Top) ? 0 : display.Height;
        }
        else if (!anchor.HasFlag(AnchorStyles.Top))
        {
            bottom -= display.Height / 2;
            top -= display.Height / 2;
        }
        element.AnchorInfo = new AnchorInfo(left, top, right, bottom);
    }

    private static void UpdateAnchorsIteratively(LayoutControl control)
    {
        UpdateAnchorInfoV2(control);
        // Nothing waits below it, or it waits itself.
        if (!control.ChildControlsNeedAnchorLayout || control.Parent?.ChildControlsNeedAnchorLayout == true)
        {
            return;
        }
        foreach (LayoutControl child in control.Controls)
        {
            UpdateAnchorsIteratively(child);
        }
    }

    private static void UpdateAnchorInfoV2(LayoutControl control)
    {
        if (!control.Layout.NeedsAnchorLayout || control.Parent is not { DisplayRectangle: { } display } parent)
        {
            return;
        }
        // Taken once the holder's layout resumes, where it is held as its code runs.
        if (control.AnchorInfo is null && parent.LayoutSuspendCount != 0)
        {
            parent.ChildControlsNeedAnchorLayout = true;
            return;
        }
        // Once taken, only a change of its size or its holder takes it again.
        if (control.AnchorInfo is not null && !control.ForceAnchorCalculations)
        {
            return;
        }
        parent.ChildControlsNeedAnchorLayout = false;
        LayoutRectangle bounds = control.Bounds;
        control.AnchorInfo = new AnchorInfo(bounds.X, bounds.Y, display.Width - (bounds.X + bounds.Width), display.Height - (bounds.Y + bounds.Height));
    }

    /// <summary>A control's Dock set: docked, it takes its specified bounds again before its holder lays it out; taken off, it
    /// goes back to them.</summary>
    public static void SetDock(LayoutControl element, DockStyle value)
    {
        if (element.Layout.Dock == value)
        {
            return;
        }
        bool docked = element.Layout.NeedsDockLayout;
        element.Layout.SetDock(value);
        using LayoutTransaction _ = new(element.Parent);
        if (value != DockStyle.None)
        {
            element.SetBoundsCore(element.Layout.SpecifiedBounds(element.Bounds), BoundsSpecified.All);
        }
        else if (docked)
        {
            element.SetBoundsCore(element.Layout.SpecifiedBounds(element.Bounds), BoundsSpecified.None);
            if (element.Layout.NeedsAnchorLayout)
            {
                UpdateAnchorInfo(element);
            }
        }
    }

    /// <summary>A control's Anchor set, taking any Dock away: its distances taken, and its holder laid out, and the holder's
    /// own where an edge on the right or the bottom is let go of.</summary>
    public static void SetAnchor(LayoutControl element, AnchorStyles value)
    {
        AnchorStyles old = element.Layout.Anchor;
        if (old == value)
        {
            return;
        }
        if (element.Layout.NeedsDockLayout)
        {
            SetDock(element, DockStyle.None);
        }
        element.Layout.SetAnchor(value);
        if (element.Layout.NeedsAnchorLayout)
        {
            UpdateAnchorInfo(element);
        }
        else
        {
            element.AnchorInfo = null;
        }
        if (element.Parent is { } container)
        {
            bool released = (old.HasFlag(AnchorStyles.Right) && !value.HasFlag(AnchorStyles.Right)) || (old.HasFlag(AnchorStyles.Bottom) && !value.HasFlag(AnchorStyles.Bottom));
            if (released && container.Parent is { } above)
            {
                LayoutTransaction.DoLayout(above);
            }
            LayoutTransaction.DoLayout(container);
        }
    }
}

/// <summary>A control's distances from its holder's display rectangle, as its anchors keep them: from its near edges, and as
/// the first layout takes them from its far edges to the display rectangle's (or the middle where it is anchored to neither),
/// as the second layout its room to them.</summary>
internal readonly record struct AnchorInfo(int Left, int Top, int Right, int Bottom);
