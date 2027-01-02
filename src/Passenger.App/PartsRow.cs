using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Passenger.App;

/// <summary>A row or a column that may hold more parts than it has room for. One with no room, or with nothing to list while
/// all fit (a More), stays a child of it, measured to know when it fits again, but out of sight (<see cref="Show"/>): drawn
/// nowhere, taking no pointer, and left out of the keys' order and of what a screen reader walks, as what it does is reached
/// elsewhere then. One cut at the row's end, whose start says there are more, is drawn and pressed, but the keys and a reader
/// pass it over as they do those gone, as it is listed with them.</summary>
public abstract class PartsRow : Panel
{
    /// <summary>A part the keys and a screen reader pass over, with all it holds.</summary>
    private static readonly AttachedProperty<bool> PassedOverProperty = AvaloniaProperty.RegisterAttached<PartsRow, Control, bool>("PassedOver");

    static PartsRow()
    {
        PassedOverProperty.Changed.AddClassHandler<Control>((part, _) =>
        {
            if (part.GetVisualParent() is PartsRow row && ControlAutomationPeer.FromElement(row) is Peer heard)
            {
                heard.Retell();
            }
        });
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>A part shown as it is, or cut at the row's end, or out of sight: by its opacity, as a Width or MinWidth keeps
    /// its bounds however it is laid out.</summary>
    protected static void Show(Control part, bool shown, bool cut = false)
    {
        if (shown)
        {
            part.ClearValue(OpacityProperty);
            part.ClearValue(IsHitTestVisibleProperty);
        }
        else
        {
            part.Opacity = 0;
            part.IsHitTestVisible = false;
        }
        bool passed = !shown || cut;
        if (passed)
        {
            KeyboardNavigation.SetIsTabStop(part, false);
            KeyboardNavigation.SetTabNavigation(part, KeyboardNavigationMode.None);
        }
        else
        {
            part.ClearValue(KeyboardNavigation.IsTabStopProperty);
            part.ClearValue(KeyboardNavigation.TabNavigationProperty);
        }
        part.SetValue(PassedOverProperty, passed);
    }

    /// <summary>Whether a part was last left out of sight, or cut.</summary>
    protected static bool IsPassedOver(Control part) => part.GetValue(PassedOverProperty);

    /// <summary>The row to a screen reader: its parts but those passed over.</summary>
    private sealed class Peer(PartsRow row) : NoneAutomationPeer(row)
    {
        protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() =>
            base.GetChildrenCore()?.Where(part => part is not ControlAutomationPeer { Owner: { } held } || !held.GetValue(PassedOverProperty)).ToList();

        public void Retell() => InvalidateChildren();
    }
}
