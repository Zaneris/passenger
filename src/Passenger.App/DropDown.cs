using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A drop-down of Passenger's own, a form's (<see cref="FormDropDown"/>) or a tool window's (<see
/// cref="ToolDropDown"/>), whose choices given words (<see cref="Choices"/>) are said in the language in force wherever
/// they stand: each in its list, closed or open, and the chosen one in the closed box, as the language changes and as
/// the box is shown again. The box shows the words its choice had as it was chosen, and a choice in a list not open is in
/// no window, so neither would follow the language otherwise.</summary>
public abstract class DropDown : ComboBox
{
    /// <summary>A drop-down's choices, each given its words (<see cref="ShownWords"/>).</summary>
    public static ComboBoxItem[] Choices(IEnumerable<Words> choices) => [.. choices.Select(c => new ComboBoxItem { [ShownWords.ContentProperty] = c })];

    /// <summary>Every drop-down, Passenger's own or not, keeps what its open list asks to be brought into view to that list:
    /// an item of the list (in the window's overlay) asks as it takes the keys while the list opens, and carried on to the
    /// list or page the box stands in, that request scrolled it toward the item, handing a row's box to another row and
    /// closing it. One that is typed in keeps the keys in its field as its list opens: the arrows choose from the
    /// list (<see cref="ChooseByKeys"/>), and the field is heard by the box's name.</summary>
    public static void Install()
    {
        RequestBringIntoViewEvent.AddClassHandler<ComboBox>((box, e) =>
        {
            if (e.TargetObject is Visual asking && asking != box && !box.IsVisualAncestorOf(asking))
            {
                e.Handled = true;
            }
        });
        KeyDownEvent.AddClassHandler<ComboBox>(ChooseByKeys, RoutingStrategies.Tunnel);
        IsDropDownOpenProperty.Changed.AddClassHandler<ComboBox>((box, _) => box.ClearValue(HeldProperty));
        TemplateAppliedEvent.AddClassHandler<ComboBox>((box, e) =>
        {
            if (e.NameScope.Find<TextBox>("PART_EditableTextBox") is { } typed)
            {
                AutomationProperties.SetLabeledBy(typed, box);
            }
        });
    }

    /// <summary>What an open drop-down that is typed in held before the arrows moved its choice: its choice and its words.</summary>
    private static readonly AttachedProperty<(int Index, string? Text)?> HeldProperty = AvaloniaProperty.RegisterAttached<ComboBox, (int, string?)?>("Held", typeof(DropDown));

    /// <summary>The keys in the field of an open drop-down that is typed in: Down and Up choose the one after or before the
    /// choice it holds, the first with none, the field following; Enter closes the list on what the field holds; Escape
    /// closes it on what it held before.</summary>
    private static void ChooseByKeys(ComboBox box, KeyEventArgs e)
    {
        if (box is not { IsEditable: true, IsDropDownOpen: true } || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Down or Key.Up when box.ItemCount > 0:
                if (box.GetValue(HeldProperty) is null)
                {
                    box.SetValue(HeldProperty, (box.SelectedIndex, box.Text));
                }
                box.SelectedIndex = box.SelectedIndex < 0 ? 0 : Math.Clamp(box.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, box.ItemCount - 1);
                box.ScrollIntoView(box.SelectedIndex);
                break;
            case Key.Enter:
                box.IsDropDownOpen = false;
                break;
            case Key.Escape when box.GetValue(HeldProperty) is { } held:
                box.SelectedIndex = held.Index;
                box.Text = held.Text;
                box.IsDropDownOpen = false;
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Styled as the drop-down it is.</summary>
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected DropDown() => ShownWords.Follow(this, SayChoices);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SayChoices();
    }

    /// <summary>Each choice's words said now, and the chosen one's shown closed as Avalonia shows a choice's words, where
    /// no template of its own shows it: as a choice is given other words too.</summary>
    internal void SayChoices()
    {
        foreach (ComboBoxItem choice in Items.OfType<ComboBoxItem>())
        {
            ShownWords.SayNow(choice);
        }
        if (SelectionBoxItemTemplate is null && SelectedItem is ComboBoxItem { Content: string said } && !Equals(SelectionBoxItem, said))
        {
            SelectionBoxItem = said;
        }
    }
}
