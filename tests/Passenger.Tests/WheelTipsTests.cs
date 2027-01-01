using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App;

namespace Passenger.Tests;

/// <summary>The tips of a list's rows as the list is scrolled under a pointer that rests on it.</summary>
public sealed class WheelTipsTests
{
    /// <summary>A tip opens where the pointer rests. A turn of the wheel closes it, and none opens of the rows it brings there
    /// while it turns, which would be made and laid out at every step; once it rests, with no move of the pointer, the tip of
    /// the row under it opens, and closes as the pointer goes to another.</summary>
    [AvaloniaFact]
    public void No_tip_opens_while_the_wheel_turns_and_that_of_the_row_it_brought_does_once_it_rests()
    {
        ListBox list = new()
        {
            ItemsSource = Enumerable.Range(0, 400).ToArray(),
            ItemTemplate = new FuncDataTemplate<int>((row, _) => new Border { Height = 24, Background = Avalonia.Media.Brushes.Transparent, [ToolTip.TipProperty] = row }),
        };
        // Each row's tip reaches to the next row's, so wherever the wheel rests one is under the pointer.
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>()) { Setters = { new Setter(ListBoxItem.PaddingProperty, default(Thickness)), new Setter(ListBoxItem.MarginProperty, default(Thickness)) } });
        Window window = new() { Width = 400, Height = 300, Content = list };
        List<Border> opened = [];
        using IDisposable tips = ToolTip.IsOpenProperty.Changed.AddClassHandler<Border>((row, change) =>
        {
            // One refused as it opens is closed again before this hears that it opened.
            if (change.NewValue is true && ToolTip.GetIsOpen(row))
            {
                opened.Add(row);
            }
        });
        window.Show();
        try
        {
            Ui.Settle();
            Point middle = new(200, 150);
            window.MouseMove(middle);
            Ui.WaitFor(() => opened is [_], "the tip of the row the pointer rests on");
            object? first = ToolTip.GetTip(opened[0]);
            // The wheel's rest held off, so that a slow machine's step is never taken for one.
            using (PointerTips.HoldRest())
            {
                for (int step = 0; step < 6; step++)
                {
                    window.MouseWheel(middle, new Vector(0, -1));
                    Assert.False(ToolTip.GetIsOpen(opened[0]), "A turn of the wheel left the tip open");
                    Ui.Settle();
                    // Longer than a tip takes to open after another, and in the end longer than the first does.
                    Ui.Hold(TimeSpan.FromMilliseconds(step == 5 ? 1_000 : 150), "a tip of the row under the pointer to have opened");
                }
                Assert.True(opened.Count == 1, $"Six steps of the wheel opened {opened.Count - 1} tips of the rows they went past");
            }
            Ui.WaitFor(() => opened.Count == 2, () => "the tip of the row the wheel brought under the pointer, the pointer not moved: those of "
                + $"{string.Join(", ", opened.Select(ToolTip.GetTip))} opened, {window.InputHitTest(middle)} is under it, and the window has it: {window.IsPointerOver}");
            Assert.True(window.InputHitTest(middle) is Visual under && (under == opened[1] || opened[1].IsVisualAncestorOf(under)) && ToolTip.GetIsOpen(opened[1]) && !Equals(ToolTip.GetTip(opened[1]), first), "The tip that opened once the wheel rested is not that of the row under the pointer");
            window.MouseMove(middle + new Point(0, 60));
            Ui.WaitFor(() => !ToolTip.GetIsOpen(opened[1]), "the tip to close as the pointer went to another row");

            // A press closes the tip the wheel's rest opened, as it does any.
            opened.Clear();
            window.MouseWheel(middle, new Vector(0, -1));
            Ui.WaitFor(() => opened.Count > 0 && ToolTip.GetIsOpen(opened[^1]), "the tip of the row another turn of the wheel brought");
            window.MouseDown(middle, MouseButton.Left);
            window.MouseUp(middle, MouseButton.Left);
            Assert.False(ToolTip.GetIsOpen(opened[^1]), "A press left the tip open over what was pressed");
        }
        finally
        {
            window.Close();
        }
    }
}
