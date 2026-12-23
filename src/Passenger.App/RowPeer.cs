using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A list whose rows a screen reader meets by their <see cref="RowPeer"/>: a list of boxes to tick
/// (<see cref="CheckRows"/>), one listing what it refuses greyed, its row's tip saying why.</summary>
public sealed class RowList : ListBox
{
    protected override Type StyleKeyOverride => typeof(ListBox);

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new RowItem();

    private sealed class RowItem : ListBoxItem
    {
        protected override Type StyleKeyOverride => typeof(ListBoxItem);

        protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);
    }
}

/// <summary>A list's row as a screen reader meets it: named by the words it shows (<see cref="ReusedRows"/>), its help what
/// its tip says (why it is greyed, where it is), as a control's tip is its help, and, where the row has a box
/// (<see cref="Ticks"/>), whether it is ticked, told as that changes, since the keys stay on the row as Space ticks it. The
/// system is told the box's state by its own bridge; macOS, which takes none of a row, hears it in the row's words.</summary>
public class RowPeer : ListItemAutomationPeer, IToggleProvider
{
    /// <summary>Whether the system takes a row's ticked state beside its name.</summary>
    private static readonly bool StateToldApart = !OperatingSystem.IsMacOS();

    /// <summary>The boxes of a row, of which the one shown says its state.</summary>
    private static readonly AttachedProperty<CheckBox[]?> BoxesProperty = AvaloniaProperty.RegisterAttached<RowPeer, Control, CheckBox[]?>("Boxes");

    /// <summary>Whether the row was ticked when a reader was last told; null where it had no box.</summary>
    private ToggleState? told;

    internal RowPeer(ListBoxItem owner)
        : base(owner) => told = State;

    /// <summary>Makes a box the one <paramref name="row"/> ticks (one for each kind of item it shows, of which it shows one):
    /// named by the row's words, and its state said by the row.</summary>
    public static void Ticks(Control row, params CheckBox[] boxes)
    {
        row.SetValue(BoxesProperty, boxes);
        foreach (CheckBox box in boxes)
        {
            AutomationProperties.SetLabeledBy(box, row);
            box.IsCheckedChanged += (_, _) => (box.FindLogicalAncestorOfType<ListBoxItem>() is { } item ? FromElement(item) as RowPeer : null)?.TellTicked();
        }
    }

    /// <summary>The row its container shows, as <see cref="ReusedRows"/> made it.</summary>
    private Control? Shown => (Owner as ListBoxItem)?.Presenter?.Content as Control;

    private CheckBox? Box => Shown is { } row ? row.GetValue(BoxesProperty)?.FirstOrDefault(box => ReusedRows.ShownIn(box, row)) : null;

    private ToggleState? State => Box is not { } box ? null : box.IsChecked switch { true => ToggleState.On, false => ToggleState.Off, _ => ToggleState.Indeterminate };

    public ToggleState ToggleState => State ?? ToggleState.Off;

    /// <summary>Ticks or clears the row's box as a click on it does, one showing part ticked whole.</summary>
    public void Toggle()
    {
        EnsureEnabled();
        if (Box is { IsEffectivelyEnabled: true } box)
        {
            box.IsChecked = box.IsChecked != true;
        }
    }

    protected override string? GetNameCore()
    {
        string? words = base.GetNameCore();
        return StateToldApart || State is not { } state || string.IsNullOrWhiteSpace(words) ? words : (state switch
        {
            ToggleState.On => SharedWords.RowTicked(row: Words.Verbatim(words)),
            ToggleState.Off => SharedWords.RowNotTicked(row: Words.Verbatim(words)),
            _ => SharedWords.RowPartlyTicked(row: Words.Verbatim(words)),
        }).Shown;
    }

    protected override string? GetHelpTextCore() => base.GetHelpTextCore() is { Length: > 0 } own ? own : Shown is { } row ? ReusedRows.TipsShown(row) : null;

    protected override object? GetProviderCore(Type providerType) =>
        providerType == typeof(IToggleProvider) && (!StateToldApart || Box is null) ? null : base.GetProviderCore(providerType);

    /// <summary>Tells a reader whether the row is ticked now, where that changed.</summary>
    private void TellTicked()
    {
        ToggleState? was = told;
        told = State;
        if (told == was)
        {
            return;
        }
        PeerChanges.Tell(this, TogglePatternIdentifiers.ToggleStateProperty, was, told);
        if (!StateToldApart && Owner.IsKeyboardFocusWithin)
        {
            Announcer.Of(TopLevel.GetTopLevel(Owner))?.Tell(Words.Verbatim(GetName()), Urgency.Polite, Owner);
        }
    }
}
