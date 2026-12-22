using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
    /// closing it. The field of one that is typed in, which has the keys, is heard by the box's name.</summary>
    public static void Install()
    {
        RequestBringIntoViewEvent.AddClassHandler<ComboBox>((box, e) =>
        {
            if (e.TargetObject is Visual asking && asking != box && !box.IsVisualAncestorOf(asking))
            {
                e.Handled = true;
            }
        });
        TemplateAppliedEvent.AddClassHandler<ComboBox>((box, e) =>
        {
            if (e.NameScope.Find<TextBox>("PART_EditableTextBox") is { } typed)
            {
                AutomationProperties.SetLabeledBy(typed, box);
            }
        });
    }

    /// <summary>Styled as the drop-down it is.</summary>
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UiLanguage.Changed += FollowLanguage;
        SayChoices();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        UiLanguage.Changed -= FollowLanguage;
    }

    private void FollowLanguage(object? sender, EventArgs e) => SayChoices();

    /// <summary>Each choice's words said now, and the chosen one's shown closed as Avalonia shows a choice's words, where
    /// no template of its own shows it.</summary>
    private void SayChoices()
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
