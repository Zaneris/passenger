using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>Several controls of one holder chosen and arranged on a form's drawing: which ones a frame drawn on their holder
/// touches, and the edits that line them up, size them alike or space them evenly. The control chosen last is the one the
/// others are measured from.</summary>
public static class FormArranging
{
    /// <summary>The least controls an arrangement is of: spacing has an inner one to move.</summary>
    public static int Least(FormArrangement how) => how is FormArrangement.SpaceAcross or FormArrangement.SpaceDown ? 3 : 2;

    /// <summary>Whether a component may be chosen beside others: a control in a holder, drawn, and no part of its holder's own (a
    /// split container's panel).</summary>
    public static bool Joins(DesignedBox box) => box is { Control: true, Parent: not null, Width: > 0 } && !box.Field.Contains('.');

    /// <summary>The controls a holder holds that a frame (<paramref name="frame"/>, all of them for none) touches, the one nearest
    /// its top left corner last.</summary>
    public static IReadOnlyList<DesignedBox> Touched(IReadOnlyList<DesignedBox> boxes, string holder, (double X, double Y, double Width, double Height)? frame = null) =>
        [.. boxes.Where(b => b.Parent == holder && Joins(b) && (frame is not var (x, y, width, height) || b.X < x + width && x < b.X + b.Width && b.Y < y + height && y < b.Y + b.Height))
            .OrderByDescending(b => b.Y).ThenByDescending(b => b.X)];

    /// <summary>The controls chosen in the turn that brings them to the front, or sends them back, with their order among
    /// themselves kept: the frontmost to the front last, or to the back first.</summary>
    public static IReadOnlyList<string> Restacked(IReadOnlyList<DesignedBox> boxes, IReadOnlyList<string> chosen, bool front)
    {
        // A drawing lists a holder's controls front first.
        List<string> stacked = [.. boxes.Select(b => b.Field).Where(chosen.Contains)];
        if (front)
        {
            stacked.Reverse();
        }
        return stacked;
    }

    /// <summary>The moves and the resizes, one a control, that arrange the controls chosen as asked; none for those in place.</summary>
    public static IReadOnlyList<DesignEdit> Edits(FormArrangement how, IReadOnlyList<DesignedBox> chosen)
    {
        if (chosen.Count < Least(how))
        {
            return [];
        }
        DesignedBox from = chosen[^1];
        return how switch
        {
            FormArrangement.Lefts => Moved(b => (from.X - b.X, 0)),
            FormArrangement.Centers => Moved(b => (from.X + (from.Width / 2) - (b.X + (b.Width / 2)), 0)),
            FormArrangement.Rights => Moved(b => (from.X + from.Width - (b.X + b.Width), 0)),
            FormArrangement.Tops => Moved(b => (0, from.Y - b.Y)),
            FormArrangement.Middles => Moved(b => (0, from.Y + (from.Height / 2) - (b.Y + (b.Height / 2)))),
            FormArrangement.Bottoms => Moved(b => (0, from.Y + from.Height - (b.Y + b.Height))),
            FormArrangement.SameWidth => Sized(b => (from.Width, b.Height)),
            FormArrangement.SameHeight => Sized(b => (b.Width, from.Height)),
            FormArrangement.SameSize => Sized(_ => (from.Width, from.Height)),
            _ => Spaced(how == FormArrangement.SpaceAcross),
        };

        IReadOnlyList<DesignEdit> Moved(Func<DesignedBox, (double Across, double Down)> by) => [.. chosen.Select(b => MovedBy(b, by(b))).OfType<DesignEdit>()];

        IReadOnlyList<DesignEdit> Sized(Func<DesignedBox, (double Width, double Height)> to) =>
            [.. chosen.Where(b => to(b) != (b.Width, b.Height)).Select(b => SizedTo(b, to(b).Width, to(b).Height))];

        // The outer two stay, the gaps between one and the next made alike; controls too wide for the room overlap alike.
        IReadOnlyList<DesignEdit> Spaced(bool across)
        {
            List<DesignedBox> inOrder = [.. chosen.OrderBy(b => Start(b)).ThenBy(b => Start(b) + Length(b))];
            double gap = (Start(inOrder[^1]) - Start(inOrder[0]) - inOrder.SkipLast(1).Sum(Length)) / (inOrder.Count - 1);
            double at = Start(inOrder[0]);
            List<DesignEdit> spaced = [];
            foreach (DesignedBox box in inOrder)
            {
                if (MovedBy(box, across ? (at - box.X, 0) : (0, at - box.Y)) is { } moved)
                {
                    spaced.Add(moved);
                }
                at += Length(box) + gap;
            }
            return spaced;

            double Start(DesignedBox box) => across ? box.X : box.Y;
            double Length(DesignedBox box) => across ? box.Width : box.Height;
        }
    }

    /// <summary>An edit that says what is wanted from where the controls stand, a size by so much or an arrangement, as the moves
    /// and resizes that come to it in a drawing of the form; null where it changes nothing there. Any other as it is.</summary>
    public static DesignEdit? Standing(DesignEdit edit, IReadOnlyList<DesignedBox> boxes)
    {
        if (edit is not ({ Kind: DesignEditKinds.Grow } or { How: not null }))
        {
            return edit;
        }
        IReadOnlyList<DesignedBox> chosen = [.. edit.Components.Select(c => boxes.FirstOrDefault(b => b.Field == c)).OfType<DesignedBox>()];
        IReadOnlyList<DesignEdit> each = edit.Kind == DesignEditKinds.Grow ? [.. chosen.Select(b => SizedTo(b, b.Width + edit.X, b.Height + edit.Y))]
            : Edits(edit.How!.Value, chosen);
        return each.Count == 0 ? null : each is [{ Kind: DesignEditKinds.Resize } only] && chosen.Count == 1 ? only : new DesignEdit(DesignEditKinds.Arrange) { Components = edit.Components, Each = each };
    }

    /// <summary>A step a held key asks again put into the one of that key still waiting; null where they are not of one kind and
    /// the same controls.</summary>
    public static DesignEdit? Joined(DesignEdit waiting, DesignEdit further)
    {
        bool alike = waiting.Kind == further.Kind && waiting.Kind is DesignEditKinds.Move or DesignEditKinds.Grow or DesignEditKinds.Arrange
            && waiting.Parent is null && further.Parent is null && waiting.How is null && waiting.Components.SequenceEqual(further.Components);
        if (!alike || (waiting.Each is null) != (further.Each is null) || waiting.Each?.Count != further.Each?.Count)
        {
            return null;
        }
        List<DesignEdit?>? each = waiting.Each?.Zip(further.Each!, Joined).ToList();
        return each?.Contains(null) == true ? null
            : waiting with { X = waiting.X + further.X, Y = waiting.Y + further.Y, Each = each is null ? null : [.. each.OfType<DesignEdit>()] };
    }

    /// <summary>A control's move by a distance, in whole units; null where it stays.</summary>
    private static DesignEdit? MovedBy(DesignedBox box, (double Across, double Down) by)
    {
        (int x, int y) = ((int)Math.Round(by.Across, MidpointRounding.AwayFromZero), (int)Math.Round(by.Down, MidpointRounding.AwayFromZero));
        return (x, y) == (0, 0) ? null : new DesignEdit(DesignEditKinds.Move) { Components = [box.Field], X = x, Y = y };
    }

    /// <summary>A control's resize where it stands.</summary>
    public static DesignEdit SizedTo(DesignedBox box, double width, double height) =>
        new(DesignEditKinds.Resize) { Components = [box.Field], X = (int)box.X, Y = (int)box.Y, Width = (int)Math.Max(1, width), Height = (int)Math.Max(1, height) };
}
