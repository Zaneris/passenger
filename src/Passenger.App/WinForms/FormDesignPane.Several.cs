using Avalonia;
using Avalonia.Controls;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.App.WinForms;

/// <summary>Several controls of one holder chosen together: by a frame drawn on their holder's ground, which takes what it
/// touches, by a click with Shift or the command key held, which adds or takes out one, or all of them at once. The one chosen
/// last has the handles; a line stands round each of the others. They move, size, are given values and are deleted together,
/// one step of Undo.</summary>
public sealed partial class FormDesignPane
{
    /// <summary>The fields of those chosen beside <see cref="Chosen"/>, in the order they were.</summary>
    private readonly List<string> beside = [];

    /// <summary>The lines round those chosen beside it, made as many as have been needed.</summary>
    private readonly List<Border> besides = [];

    /// <summary>The fields of those chosen beside <see cref="Chosen"/>, drawn yet or not.</summary>
    public IReadOnlyList<string> ChosenBeside => beside;

    /// <summary>Everything chosen, the one chosen last, which the others are measured from, at the end; empty while nothing is.</summary>
    public IReadOnlyList<DesignedBox> AllChosen => Chosen is not { } last ? [] : [.. beside.Select(BoxOf).OfType<DesignedBox>(), last];

    /// <summary>Chooses every control of the container chosen, the chosen control's own where it holds none.</summary>
    public void ChooseAll()
    {
        if (FormArranging.Touched(design.Components, Holder) is { Count: > 0 } held)
        {
            Together(held);
        }
    }

    /// <summary>Chooses controls together by their fields, the last of them the one the others are measured from, whether the
    /// frame draws them yet or not.</summary>
    public void Choose(IReadOnlyList<string> fields)
    {
        Choose(fields[^1]);
        beside.Clear();
        beside.AddRange(fields.SkipLast(1));
        ShowOutline();
    }

    private void Together(IReadOnlyList<DesignedBox> chosen)
    {
        beside.Clear();
        beside.AddRange(chosen.SkipLast(1).Select(c => c.Field));
        Chosen = chosen[^1];
        wanted = Chosen.Field;
        ShowOutline();
        ComponentChosen?.Invoke(this, Chosen);
        TakeKeys();
    }

    /// <summary>A component pressed: one of several chosen is the last of them now, any other chosen alone.</summary>
    private void PickedAmong(DesignedBox pressed)
    {
        if (beside.Contains(pressed.Field))
        {
            Together([.. AllChosen.Where(c => c.Field != pressed.Field), pressed]);
        }
        else if (beside.Count == 0 || pressed.Field != Chosen?.Field)
        {
            Picked(pressed);
        }
    }

    /// <summary>A control pressed with Shift or the command key, chosen beside the others its holder holds, or no longer where it
    /// was; false for one that is no neighbour of theirs.</summary>
    private bool Toggled(DesignedBox pressed)
    {
        if (!FormArranging.Joins(pressed) || Chosen is not { } last || !FormArranging.Joins(last) || last.Parent != pressed.Parent)
        {
            return false;
        }
        List<DesignedBox> now = [.. AllChosen.Where(c => c.Field != pressed.Field)];
        if (now.Count == AllChosen.Count)
        {
            now.Add(pressed);
        }
        if (now.Count > 0)
        {
            Together(now);
        }
        return true;
    }

    /// <summary>The frame a drag draws on its holder's ground, no further than the holder.</summary>
    private static Rect Drawn(Press press, Point at) =>
        new Rect(new Point(Math.Min(press.Start.X, at.X), Math.Min(press.Start.Y, at.Y)), new Point(Math.Max(press.Start.X, at.X), Math.Max(press.Start.Y, at.Y)))
            .Intersect(new Rect(press.Box.X, press.Box.Y, press.Box.Width, press.Box.Height));

    /// <summary>What a frame touches chosen, beside those chosen before where it <paramref name="adds"/>; its holder stays chosen
    /// where it touches nothing.</summary>
    private void Framed(DesignedBox holder, Rect frame, bool adds)
    {
        IReadOnlyList<DesignedBox> touched = FormArranging.Touched(design.Components, holder.Field, (frame.X, frame.Y, frame.Width, frame.Height));
        if (touched.Count > 0)
        {
            Together(adds ? [.. AllChosen.Where(c => touched.All(t => t.Field != c.Field)), .. touched] : touched);
        }
    }

    private void MoveChosen(int dx, int dy, string? into, bool held = false)
    {
        IReadOnlyList<DesignedBox> moved = AllChosen;
        Ask(moved.Count == 1 || into is not null
            ? new DesignEdit(DesignEditKinds.Move) { Components = [.. moved.Select(c => c.Field)], X = dx, Y = dy, Parent = into }
            : Arranging(moved, [.. moved.Select(c => new DesignEdit(DesignEditKinds.Move) { Components = [c.Field], X = dx, Y = dy })]), held);
    }

    private void SizeChosen(int dx, int dy, bool held) =>
        Ask(new DesignEdit(DesignEditKinds.Grow) { Components = [.. AllChosen.Select(c => c.Field)], X = dx, Y = dy }, held);

    /// <summary>Asks for a step, the one of its key still waiting taking it where the key is held down.</summary>
    private void Ask(DesignEdit step, bool held)
    {
        if (!design.Joins(step = step with { Held = held }))
        {
            EditRequested?.Invoke(this, step);
        }
    }

    /// <summary>Several controls' moves and resizes as one edit.</summary>
    public static DesignEdit Arranging(IReadOnlyList<DesignedBox> chosen, IReadOnlyList<DesignEdit> each) =>
        new(DesignEditKinds.Arrange) { Components = [.. chosen.Select(c => c.Field)], Each = each };

    /// <summary>The lines round those chosen beside the last, as far from their places as a drag has taken them.</summary>
    private void ShowBeside(double dx, double dy)
    {
        List<DesignedBox> shown = design.Frame is null ? [] : [.. AllChosen.SkipLast(1)];
        while (besides.Count < shown.Count)
        {
            Border made = new() { BorderThickness = new Thickness(Hairlines.Width), IsHitTestVisible = false };
            made.Bind(Border.BorderBrushProperty, made.GetResourceObservable(TokenKeys.Accent));
            besides.Add(made);
            marks.Children.Insert(0, made);
        }
        for (int i = 0; i < besides.Count; i++)
        {
            Border line = besides[i];
            line.IsVisible = i < shown.Count;
            if (line.IsVisible)
            {
                Canvas.SetLeft(line, shown[i].X + dx - Hairlines.Width);
                Canvas.SetTop(line, shown[i].Y + dy - Hairlines.Width);
                line.Width = shown[i].Width + (2 * Hairlines.Width);
                line.Height = shown[i].Height + (2 * Hairlines.Width);
            }
        }
    }
}
