using Avalonia.Automation;
using Avalonia.Controls;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Every box a number is typed in: a quantity written and read as the language in force writes numbers, at a
/// number of places ("10,000", in German "10.000"), again as the language changes, as its note and every message write
/// one; a number that names something (a port) in its digits alone. Each NumericUpDown is made through here.</summary>
public static class NumberBoxes
{
    /// <summary>A box of a quantity, to <paramref name="places"/> places.</summary>
    public static NumericUpDown Counting(NumericUpDown box, int places = 0) =>
        Held(box, places == 0 ? "#,0" : "#,0." + new string('0', places));

    /// <summary>A box of a number that names something rather than counts it, a port's: its digits alone.</summary>
    public static NumericUpDown Naming(NumericUpDown box) => Held(box, "0");

    private static NumericUpDown Held(NumericUpDown box, string format)
    {
        box.FormatString = format;
        box.NumberFormat = UiLanguage.InForce.Formats.NumberFormat;
        void Follow(object? sender, EventArgs e) => box.NumberFormat = UiLanguage.InForce.Formats.NumberFormat;
        box.AttachedToVisualTree += (_, _) =>
        {
            Follow(null, EventArgs.Empty);
            UiLanguage.Changed += Follow;
        };
        box.DetachedFromVisualTree += (_, _) => UiLanguage.Changed -= Follow;
        // The keys are in the field its template holds, which a screen reader hears by the box's name.
        box.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<TextBox>("PART_TextBox") is { } typed)
            {
                AutomationProperties.SetLabeledBy(typed, box);
            }
        };
        return box;
    }
}
