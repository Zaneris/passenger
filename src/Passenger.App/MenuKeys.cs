using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The menu of what has the keys, opened from the keys one way in every window and dialog: by the menu key, by
/// Shift+F10 and by Show Context Menu's own keys and name. It opens as the key goes down and stays as it is let go, at the
/// caret or under the chosen row, its first item that can run taking the keys, which go back as it closes. Of the UI
/// thread.</summary>
internal static class MenuKeys
{
    /// <summary>Whether a menu is being asked for here, so the one that opens is the keys'.</summary>
    private static bool asked;

    /// <summary>Has every control take the keys no keymap took before it, and every menu they open give its first item the
    /// keys. Added once.</summary>
    public static void Install()
    {
        InputElement.KeyDownEvent.AddClassHandler<Control>(OnKeyDown);
        InputElement.GotFocusEvent.AddClassHandler<MenuBase>((menu, _) =>
        {
            if (asked)
            {
                // Posted: its items are laid out by then.
                Dispatcher.UIThread.Post(() => TakeFirst(menu.GetLogicalChildren()));
            }
        }, handledEventsToo: true);
    }

    /// <summary>Takes from the platform its own keys for a control's menu, by which Avalonia opens one, and closes any open,
    /// as the key is let go: the release of the key that opened a menu here closed it at once.</summary>
    public static void TakeFrom(Application app) => app.PlatformSettings?.HotkeyConfiguration.OpenContextMenu.Clear();

    /// <summary>Opens the menu of what has the keys, whichever window it is in; false where it has none.</summary>
    public static bool Open(object? focused)
    {
        asked = true;
        try
        {
            switch (focused)
            {
                case CodeEditor editor:
                    editor.RequestContextMenu();
                    return true;
                case Control control:
                    return Ask(control);
                default:
                    return false;
            }
        }
        finally
        {
            asked = false;
        }
    }

    /// <summary>The first of a menu's items that can run takes the keys, its ring showing, as the arrows give them.</summary>
    public static void TakeFirst(IEnumerable<object?> items)
    {
        if (items.OfType<MenuItem>().FirstOrDefault(i => i.IsEffectivelyEnabled) is { } first)
        {
            KeysRule.Give(first, again: first.IsFocused);
        }
    }

    /// <summary>Asks a control for its menu, its own or its list's placed where the keys are; one its owner makes is placed
    /// there by its owner. A list with nothing to offer leaves it to what it stands in, so each menu on the way is placed, and
    /// those that didn't open are put back.</summary>
    private static bool Ask(Control control)
    {
        List<(Control Owner, Action Back)> placed = [];
        foreach (Control owner in control.GetSelfAndVisualAncestors().OfType<Control>())
        {
            if (owner.ContextMenu is { } menu)
            {
                placed.Add((owner, ListMenus.PlaceForKeys(menu, control)));
            }
            else if (owner.ContextFlyout is PopupFlyoutBase flyout)
            {
                placed.Add((owner, Place(flyout, owner)));
            }
        }
        ContextRequestedEventArgs request = new();
        control.RaiseEvent(request);
        foreach ((Control owner, Action back) in placed)
        {
            if (owner is not { ContextMenu.IsOpen: true } and not { ContextFlyout.IsOpen: true })
            {
                back();
            }
        }
        return request.Handled;
    }

    /// <summary>Stands a control's flyout under its caret, where it is a field, else under its start. Gives what puts it back
    /// as it stood, run as it closes too.</summary>
    private static Action Place(PopupFlyoutBase flyout, Control control)
    {
        (PlacementMode Placement, double Across, double Down) was = (flyout.Placement, flyout.HorizontalOffset, flyout.VerticalOffset);
        Point at = (control as TextBox)?.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } typed
            && typed.TranslatePoint(typed.TextLayout.HitTestTextPosition(typed.CaretIndex).BottomLeft, control) is { } caret ? caret : new Point(0, control.Bounds.Height);
        flyout.Placement = PlacementMode.BottomEdgeAlignedLeft;
        (flyout.HorizontalOffset, flyout.VerticalOffset) = (at.X, at.Y - control.Bounds.Height);
        flyout.Closed += Closed;
        return Back;

        void Closed(object? sender, EventArgs e) => Back();

        void Back()
        {
            flyout.Closed -= Closed;
            (flyout.Placement, flyout.HorizontalOffset, flyout.VerticalOffset) = was;
        }
    }

    /// <summary>The menu key and Shift+F10, and the keymap's keys in a window it does not reach (a dialog), pressed on what
    /// has the keys. In a menu they do nothing, as the key that opened it repeats while it is held.</summary>
    private static void OnKeyDown(Control control, KeyEventArgs e)
    {
        if (!e.Handled && e.Source == control && Asks(e))
        {
            e.Handled = control is MenuBase or MenuItem || Open(control);
        }
    }

    private static bool Asks(KeyEventArgs e) =>
        e is { Key: Key.Apps, KeyModifiers: KeyModifiers.None } or { Key: Key.F10, KeyModifiers: KeyModifiers.Shift } || AppActions.Presses(AppActions.ShowContextMenu, e);
}
