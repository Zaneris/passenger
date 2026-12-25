using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace.WinForms;

namespace Passenger.App.WinForms;

/// <summary>The order the Tab key goes through a form's controls, seen and set on the form: while it is, each control has its
/// number at its corner, after its holders' own, and a press on one, or Space on the one chosen, gives it the next number
/// (<see cref="FormTabOrder"/>). Escape, Enter or the button on the design's bar ends it, the numbers given written as one step
/// of Undo.</summary>
public sealed partial class FormDesignPane
{
    /// <summary>The controls' numbers, over everything else drawn on the form.</summary>
    private readonly Canvas numbers = new() { IsHitTestVisible = false, IsVisible = false };

    private ToggleButton? orders;

    /// <summary>How far a number stands out over its control's corner.</summary>
    private const double NumberOut = 9;

    /// <summary>The numbering under way; none while none is.</summary>
    private FormTabOrder? ordering;

    /// <summary>Whether the controls are being numbered.</summary>
    public bool Ordering => ordering is not null;

    /// <summary>The number each control shows while they are being numbered, by its field.</summary>
    public IReadOnlyDictionary<string, string> NumbersShown => numbers.Children.Where(c => numbers.IsVisible && c.IsVisible).ToDictionary(c => (string)c.Tag!, c => Tags.WordsOf((Border)c).Text ?? string.Empty);

    /// <summary>Begins numbering the form's controls, or ends it (<see cref="EndOrdering"/>).</summary>
    public void ToggleOrdering()
    {
        if (ordering is not null)
        {
            EndOrdering();
            return;
        }
        Leave(Chosen?.Field);
        ordering = new FormTabOrder();
        Focus();
        ShowOrdering();
    }

    /// <summary>Ends the numbering, what it changed written.</summary>
    private void EndOrdering()
    {
        if (ordering?.Edit(design.Components) is { } edit)
        {
            Send(edit, Chosen?.Field ?? string.Empty);
        }
        ordering = null;
        ShowOrdering();
    }

    /// <summary>A control pressed as the controls are being numbered: chosen, and given the next number.</summary>
    private void Number(DesignedBox pressed)
    {
        if (!FormTabOrder.Numbers(pressed))
        {
            return;
        }
        ordering!.Press(pressed.Field);
        ShowNumbers();
        Picked(pressed);
    }

    /// <summary>What Undo takes back while the controls are being numbered: the number given last.</summary>
    public void TakeBackNumber()
    {
        ordering?.TakeBack();
        ShowNumbers();
    }

    /// <summary>A key while the controls are being numbered; false for one that goes on as ever (Tab, from control to control).</summary>
    private bool OrderingTakes(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape or Key.Enter:
                EndOrdering();
                return true;
            case Key.Space when Chosen is { } chosen:
                Number(chosen);
                return true;
            default:
                // Nothing moves meanwhile.
                return e.Key is Key.Left or Key.Right or Key.Up or Key.Down;
        }
    }

    private void ShowOrdering()
    {
        orders!.IsChecked = Ordering;
        SayStatus();
        ShowStrips();
        ShowNumbers();
    }

    /// <summary>What the bar says: how the controls are numbered while they are, else what the designer is doing.</summary>
    private void SayStatus() => header.Say(Ordering ? FormWords.TabOrderHow : design.Status, drawn: design.Frame is not null);

    /// <summary>Each control's number at its corner, those given one now on the accent, the others on a panel's ground.</summary>
    private void ShowNumbers()
    {
        numbers.IsVisible = ordering is not null && design.Frame is not null;
        if (!numbers.IsVisible)
        {
            return;
        }
        IReadOnlyDictionary<string, int> places = ordering!.Places(design.Components);
        List<DesignedBox> shown = [.. design.Components.Where(b => places.ContainsKey(b.Field) && b.Width > 0)];
        while (numbers.Children.Count < shown.Count)
        {
            numbers.Children.Add(Tags.Number());
        }
        for (int i = 0; i < numbers.Children.Count; i++)
        {
            Border number = (Border)numbers.Children[i];
            number.IsVisible = i < shown.Count;
            if (number.IsVisible)
            {
                number.Tag = shown[i].Field;
                number.Classes.Set(StyleClasses.Given, ordering.Has(shown[i].Field));
                Tags.WordsOf(number).Text = FormTabOrder.Shown(design.Components, places, shown[i].Field);
                // Half off the corner, so a small control's words are read beside it.
                Canvas.SetLeft(number, Math.Max(0, shown[i].X - NumberOut));
                Canvas.SetTop(number, Math.Max(0, shown[i].Y - NumberOut));
            }
        }
    }
}
