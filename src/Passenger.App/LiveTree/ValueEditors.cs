using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.LiveTree;

/// <summary>A property's value as its row edits it: its name, its text, and what it is chosen from in place of typing it, if
/// anything.</summary>
public sealed record EditedValue(string Name, string Text)
{
    /// <summary>The values it takes and no other (an enum's, True and False); null where it is typed.</summary>
    public IReadOnlyList<string>? Choices { get; init; }

    /// <summary>A flags value's flags, each turned on or off alone; null for any other.</summary>
    public IReadOnlyList<string>? Flags { get; init; }

    /// <summary>A colour, alpha first; null for any other value.</summary>
    public uint? Argb { get; init; }

    /// <summary>Whether it is several things' that hold different values, its text then none.</summary>
    public bool Differs { get; init; }

    /// <summary>For flags that differ so, those any of the things holds, and whether every one does.</summary>
    public IReadOnlyDictionary<string, bool>? Held { get; init; }
}

/// <summary>The editors that stand in a value's place in its <see cref="PropertyRow"/>, one way in every list that writes values
/// (a form's component's, a XAML element's): a list of its choices, a toggle a flag, a colour's swatch and name that open the
/// picker. The row shows the one that fits its value (<see cref="Show"/>), or none, where it shows words or the box they are
/// typed in (<see cref="TypedRow{TRow, TFor}"/>).</summary>
public sealed class ValueEditors
{
    /// <summary>The most flags shown as toggles; a value of more is typed.</summary>
    private const int MostFlags = 8;

    private readonly ToolDropDown choices = new() { HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 320, IsVisible = false };
    private readonly WrapPanel flags = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border swatch = new() { Classes = { StyleClasses.Box }, Width = 22, Height = 14, BorderThickness = Hairlines.Round };
    private readonly TextBlock named = new() { Classes = { StyleClasses.Code }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button colour;

    /// <summary>The value shown; null while none is edited here.</summary>
    private EditedValue? shown;

    /// <summary>Whether the editors are being shown a value, which chooses none.</summary>
    private bool showing;

    /// <param name="grid">The row whose value they stand in the place of.</param>
    /// <param name="set">Asks for the value a choice or a flag gives: its name and its text; of flags that differ, the flag's
    /// name after the value's ("Anchor.Top"), True or False.</param>
    /// <param name="pick">Opens the colour picker over the swatch pressed, for the value and its colour.</param>
    /// <param name="again">Has the rows show their values again, once a list has settled on another row's.</param>
    public ValueEditors(PropertyRow grid, Action<string, string> set, Action<Control, EditedValue, uint> pick, Action again)
    {
        ReusedRows.Use(choices, () =>
        {
            TextBlock choice = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            return choice.Showing<string>(c => choice.Text = c);
        });
        grid.InValue(choices);
        choices.SelectionChanged += (_, _) =>
        {
            if (showing || shown is not { } value || choices.SelectedItem is not string picked || picked == value.Text)
            {
                return;
            }
            if (ChosenByPerson(choices))
            {
                set(value.Name, picked);
            }
            else
            {
                again();
            }
        };
        grid.InValue(flags);
        this.set = set;
        swatch.Bind(Border.BorderBrushProperty, swatch.GetResourceObservable(TokenKeys.FieldBorder));
        colour = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = false,
            Padding = new Thickness(Gaps.Tight, Gaps.Hair, Gaps.Normal, Gaps.Hair),
            Content = new ShrinkingRow { Spacing = Gaps.Small, Children = { swatch, named } },
        };
        ShownWords.Set(colour, ToolTip.TipProperty, WinForms.FormWords.PickColour);
        colour.Click += (_, _) =>
        {
            if (shown is { Argb: uint argb } value)
            {
                pick(colour, value, argb);
            }
        };
        grid.InValue(colour);
    }

    private readonly Action<string, string> set;

    /// <summary>The editors, of which the one shown is visible.</summary>
    public IReadOnlyList<Control> All => [choices, flags, colour];

    /// <summary>Shows the editor that fits a value, or none for null; whether one shows.</summary>
    public bool Show(EditedValue? value)
    {
        showing = true;
        shown = value;
        bool flagged = value is { Flags.Count: > 0 and <= MostFlags };
        bool coloured = value is { Argb: not null };
        bool listed = value is { Flags: null, Argb: null, Choices.Count: > 0 };
        if (listed)
        {
            choices.ItemsSource = value!.Choices;
            choices.SelectedItem = value.Differs ? null : value.Choices!.FirstOrDefault(c => c == value.Text);
            ShownWords.Set(choices, ComboBox.PlaceholderTextProperty, value.Differs ? WinForms.FormWords.Differs : null);
        }
        if (flagged)
        {
            ShowFlags(value!);
        }
        if (coloured)
        {
            swatch.Background = value!.Differs ? null : new SolidColorBrush(Color.FromUInt32(value.Argb!.Value));
            ShownWords.Set(named, TextBlock.TextProperty, value.Differs ? WinForms.FormWords.Differs : Words.Verbatim(value.Text));
            named.Classes.Set(StyleClasses.Muted, value.Differs);
        }
        (choices.IsVisible, flags.IsVisible, colour.IsVisible) = (listed, flagged, coloured);
        showing = false;
        return listed || flagged || coloured;
    }

    /// <summary>Whether a row's list was changed by the person, its list open or it holding the keys: a reused row's list
    /// settles on the choice it held for the row before as it is handed another, which is no one's choice and is shown over.</summary>
    public static bool ChosenByPerson(ComboBox box) => box.IsDropDownOpen || box.IsKeyboardFocusWithin;

    /// <summary>A flags value's flags as its text holds them.</summary>
    private static HashSet<string> Held(EditedValue value) => [.. value.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>A flags value's toggles, one a flag, each on where the value holds it: a press writes the value with that
    /// flag turned over, None where none is left.</summary>
    private void ShowFlags(EditedValue value)
    {
        HashSet<string> held = Held(value);
        while (flags.Children.Count < value.Flags!.Count)
        {
            ToggleButton made = Segments.Toggle(string.Empty);
            made.IsCheckedChanged += (_, _) =>
            {
                if (!showing && shown is { Held: { } some } differing && made.Content is string one)
                {
                    // One only some hold is given the rest first.
                    bool on = made.IsChecked == true || some.TryGetValue(one, out bool every) && !every;
                    shown = differing with { Held = new Dictionary<string, bool>(some.Where(f => f.Key != one).Concat(on ? [KeyValuePair.Create(one, true)] : [])) };
                    set($"{differing.Name}.{one}", on ? "True" : "False");
                }
                else if (!showing && shown is { Flags: { } all } now && made.Content is string flag)
                {
                    HashSet<string> turned = Held(now);
                    turned.Remove("None");
                    if (made.IsChecked == true)
                    {
                        turned.Add(flag);
                    }
                    else
                    {
                        turned.Remove(flag);
                    }
                    // The next press turns this one's value over, however long its writing takes.
                    shown = now with { Text = turned.Count == 0 ? "None" : string.Join(", ", all.Where(turned.Contains)) };
                    set(now.Name, shown.Text);
                }
            };
            flags.Children.Add(made);
        }
        for (int i = 0; i < flags.Children.Count; i++)
        {
            ToggleButton toggle = (ToggleButton)flags.Children[i];
            toggle.IsVisible = i < value.Flags.Count;
            if (toggle.IsVisible)
            {
                toggle.Content = value.Flags[i];
                toggle.IsChecked = value.Held is { } some ? some.TryGetValue(value.Flags[i], out bool every) ? every ? true : null : false : held.Contains(value.Flags[i]);
            }
        }
    }
}
