using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A scaled form's drawing in its code's units, which an edit made on it is written in: each control's place in its
/// holder and size as the code gives it wherever the scale draws that as it is drawn, else the nearest that does, its border
/// and a side it fixes never scaled, so an edit changes only what it changes; a place or size it does change is never left as
/// it was by rounding.</summary>
public sealed class FormUnits
{
    private readonly FormModel model;
    private readonly FormScale scale;
    private readonly Dictionary<string, DesignedBox> drawn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DesignedBox> units = new(StringComparer.Ordinal);

    public FormUnits(FormModel model, FormScale scale, IReadOnlyList<DesignedBox> boxes)
    {
        this.model = model;
        this.scale = scale;
        Boxes = Written(boxes, (box, side, at) => Held(box, side, at));
        foreach ((DesignedBox box, DesignedBox written) in boxes.Zip(Boxes))
        {
            drawn.TryAdd(box.Field, box);
            units.TryAdd(box.Field, written);
        }
    }

    private enum Side
    {
        X,
        Y,
        Width,
        Height,
    }

    /// <summary>The drawing's boxes in the code's units.</summary>
    public IReadOnlyList<DesignedBox> Boxes { get; }

    /// <summary>The boxes an edit's trial was laid out at: a side it left as drawn the same as before, one it changed the
    /// nearest the code's units come to; all as they are laid where the edit changes what the form scales by, its code then
    /// written anew at what it scales by now.</summary>
    public IReadOnlyList<DesignedBox> After(IReadOnlyList<DesignedBox> laid) =>
        Dimensions(laid) is { } now && Dimensions([.. drawn.Values]) is { } was && !now.SequenceEqual(was) ? laid
            : Written(laid, (box, side, at) => drawn.TryGetValue(box.Field, out DesignedBox? before) && Of(before, side) == at && Of(units[box.Field], side) is { } same ? same : Nearest(box, side, at));

    /// <summary>A place drawn in a holder's client area.</summary>
    public (int X, int Y) Place(int x, int y) => (Back(x, scale.Width), Back(y, scale.Height));

    /// <summary>A move's distance or a resize's new box, made on the drawing, in the units of <see cref="Boxes"/>; any other
    /// edit as made.</summary>
    public DesignEdit Written(DesignEdit edit)
    {
        if (edit.Each is { } each)
        {
            return edit with { Each = [.. each.Select(one => Written(one))] };
        }
        if (edit.Components is not [var changed, ..] || !drawn.TryGetValue(changed, out DesignedBox? box) || units[changed] is not { } unit)
        {
            return edit;
        }
        if (edit.Kind == DesignEditKinds.Resize && changed.Length == 0)
        {
            return edit with
            {
                Width = Changed(box, Side.Width, edit.Width - Edge(box.Width, box.ClientWidth), (int)(box.ClientWidth ?? box.Width), (int)(unit.ClientWidth ?? unit.Width)) + Edge(box.Width, box.ClientWidth),
                Height = Changed(box, Side.Height, edit.Height - Edge(box.Height, box.ClientHeight), (int)(box.ClientHeight ?? box.Height), (int)(unit.ClientHeight ?? unit.Height)) + Edge(box.Height, box.ClientHeight),
            };
        }
        if (box.Parent is not { } parent || box.Laid is not { } laid || unit.Laid is not { } was || !drawn.TryGetValue(parent, out DesignedBox? holder) || units[parent] is not { } held)
        {
            return edit;
        }
        if (edit.Kind == DesignEditKinds.Resize)
        {
            return edit with
            {
                X = Changed(box, Side.X, edit.X - (int)(holder.ClientX ?? 0), laid.X, was.X) + (int)(held.ClientX ?? 0),
                Y = Changed(box, Side.Y, edit.Y - (int)(holder.ClientY ?? 0), laid.Y, was.Y) + (int)(held.ClientY ?? 0),
                Width = Changed(box, Side.Width, edit.Width, laid.Width, was.Width),
                Height = Changed(box, Side.Height, edit.Height, laid.Height, was.Height),
            };
        }
        if (edit.Kind != DesignEditKinds.Move)
        {
            return edit;
        }
        if (edit.Parent is not { } into)
        {
            return edit with { X = Changed(box, Side.X, laid.X + edit.X, laid.X, was.X) - was.X, Y = Changed(box, Side.Y, laid.Y + edit.Y, laid.Y, was.Y) - was.Y };
        }
        if (!drawn.TryGetValue(into, out DesignedBox? target) || units[into] is not { } inside)
        {
            return edit;
        }
        (double fromX, double fromY) = ((holder.ClientX ?? 0) - (target.ClientX ?? 0), (holder.ClientY ?? 0) - (target.ClientY ?? 0));
        (int x, int y) = Place(laid.X + edit.X + (int)fromX, laid.Y + edit.Y + (int)fromY);
        return edit with { X = x - was.X - (int)((held.ClientX ?? 0) - (inside.ClientX ?? 0)), Y = y - was.Y - (int)((held.ClientY ?? 0) - (inside.ClientY ?? 0)) };
    }

    /// <summary>Boxes placed again from their holders' at sides <paramref name="sided"/> gives in the code's units, each
    /// holder's before what it holds, its edges round its client area kept.</summary>
    private List<DesignedBox> Written(IReadOnlyList<DesignedBox> boxes, Func<DesignedBox, Side, int, int> sided)
    {
        Dictionary<string, (DesignedBox Drawn, DesignedBox Unit)> placed = new(StringComparer.Ordinal);
        List<DesignedBox> written = [];
        foreach (DesignedBox box in boxes)
        {
            DesignedBox unit = box;
            if (box.Field.Length == 0)
            {
                (int width, int height) = (sided(box, Side.Width, (int)(box.ClientWidth ?? box.Width)), sided(box, Side.Height, (int)(box.ClientHeight ?? box.Height)));
                unit = box with { Width = width + Edge(box.Width, box.ClientWidth), Height = height + Edge(box.Height, box.ClientHeight), ClientWidth = width, ClientHeight = height };
            }
            else if (box.Parent is { } parent && placed.TryGetValue(parent, out (DesignedBox Drawn, DesignedBox Unit) holder))
            {
                (double fromX, double fromY) = (holder.Drawn.ClientX ?? holder.Drawn.X, holder.Drawn.ClientY ?? holder.Drawn.Y);
                (double toX, double toY) = (holder.Unit.ClientX ?? holder.Unit.X, holder.Unit.ClientY ?? holder.Unit.Y);
                // What is no control (a strip's item) is laid out by its owner, never scaled.
                DesignBounds? laid = box is { Control: true, Laid: { } at }
                    ? new DesignBounds(sided(box, Side.X, at.X), sided(box, Side.Y, at.Y), sided(box, Side.Width, at.Width), sided(box, Side.Height, at.Height)) : null;
                (double x, double y) = laid is { } moved ? (toX + moved.X, toY + moved.Y) : (toX + box.X - fromX, toY + box.Y - fromY);
                (double width, double height) = laid is { } sizedTo ? (sizedTo.Width, sizedTo.Height) : (box.Width, box.Height);
                unit = box with
                {
                    X = x, Y = y, Width = width, Height = height, Laid = laid ?? box.Laid,
                    ClientX = x + (box.ClientX - box.X), ClientY = y + (box.ClientY - box.Y),
                    ClientWidth = width - (box.Width - box.ClientWidth), ClientHeight = height - (box.Height - box.ClientHeight),
                };
            }
            if (box.Scaling is { } scaling)
            {
                unit = unit with
                {
                    Scaling = scaling with
                    {
                        Margin = Nearest(box, "Margin", [.. scaling.Margin], scale), Padding = Nearest(box, "Padding", [.. scaling.Padding], scale),
                        Least = Nearest(box, "MinimumSize", [.. scaling.Least], scale), Most = Nearest(box, "MaximumSize", [.. scaling.Most], scale),
                    },
                };
            }
            placed.TryAdd(box.Field, (box, unit));
            written.Add(unit);
        }
        return written;
    }

    /// <summary>A side as drawn before the edit: the code's own where the scale draws it so or the control fixes it, else the
    /// nearest.</summary>
    private int Held(DesignedBox box, Side side, int at) => InCode(box.Field, side) is { } code
        && (Kept(box, side) || Scaled(code, side, Border(box, side)) == at) ? code : Nearest(box, side, at);

    /// <summary>A side an edit asks for: the one it had where it is drawn the same, else the nearest, one unit at least from it.</summary>
    private int Changed(DesignedBox box, Side side, int to, int from, int was)
    {
        if (to == from)
        {
            return was;
        }
        int nearest = Nearest(box, side, to);
        return nearest == was ? was + Math.Sign(to - from) : nearest;
    }

    private int Nearest(DesignedBox box, Side side, int at) => Nearest(box, side, at, scale);

    private static int Nearest(DesignedBox box, Side side, int at, FormScale scale) =>
        Kept(box, side) ? at : Back(at - Border(box, side), side is Side.X or Side.Width ? scale.Width : scale.Height) + Border(box, side);

    /// <summary>A place's, a size's or its sides' numbers (by the property's name) nearest to what they are drawn at.</summary>
    internal static int[] Nearest(DesignedBox box, string property, int[] drawn, FormScale scale) => (property, drawn) switch
    {
        ("Location", [var x, var y]) => [Back(x, scale.Width), Back(y, scale.Height)],
        ("MinimumSize" or "MaximumSize", [0, 0]) => drawn,
        (_, [var width, var height]) => [Nearest(box, Side.Width, width, scale), Nearest(box, Side.Height, height, scale)],
        (_, [var left, var top, var right, var bottom]) => [Back(left, scale.Width), Back(top, scale.Height), Back(right, scale.Width), Back(bottom, scale.Height)],
        _ => drawn,
    };

    private int Scaled(int code, Side side, int border) => (int)Math.Round((code - border) * Factor(side)) + border;

    private float Factor(Side side) => side is Side.X or Side.Width ? scale.Width : scale.Height;

    /// <summary>A side the code gives a component: its Location's or its Size's, the form's its ClientSize's.</summary>
    private int? InCode(string component, Side side) =>
        FormModel.PairOf(model.ValueOf(component, side is Side.X or Side.Y ? "Location" : component.Length == 0 ? "ClientSize" : "Size")) is var (first, second)
            ? side is Side.X or Side.Width ? first : second : null;

    private static int Border(DesignedBox box, Side side) => box is { Field.Length: > 0, Scaling.Border: [var across, var down] } ? side switch { Side.Width => across, Side.Height => down, _ => 0 } : 0;

    private static bool Kept(DesignedBox box, Side side) => side switch
    {
        Side.Width => box.Scaling?.FixedWidth == true,
        Side.Height => box.Scaling?.FixedHeight == true,
        _ => false,
    };

    /// <summary>A side of a box as laid in its holder, the form's its client area's; none for one not laid.</summary>
    private static int? Of(DesignedBox box, Side side) => side switch
    {
        Side.X => box.Laid?.X,
        Side.Y => box.Laid?.Y,
        Side.Width => box.Field.Length == 0 ? (int?)box.ClientWidth : box.Laid?.Width,
        _ => box.Field.Length == 0 ? (int?)box.ClientHeight : box.Laid?.Height,
    };

    private static int Edge(double whole, double? client) => (int)(whole - (client ?? whole));

    private static int Back(int value, float factor) => (int)Math.Round(value / factor);

    /// <summary>What a drawing's form scales by now.</summary>
    private static IReadOnlyList<float>? Dimensions(IReadOnlyList<DesignedBox> boxes) => boxes.FirstOrDefault(b => b.Field.Length == 0)?.Scaling?.Dimensions;
}
