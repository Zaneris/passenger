using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Passenger.App;

/// <summary>The one rule for where the keys go as a dialog (<see cref="IdeWindow.FirstKeys"/>) or a popup that takes them
/// (<see cref="PopupHost"/>) opens: to what it names, a list naming its chosen row (else its first); else its first field
/// to type in; else its default button; else its first tab stop above its answers, else its Cancel, never an answer that
/// agrees; given as by Tab, so the ring shows what Enter, Space and Tab act on.</summary>
public static class KeysRule
{
    /// <summary>What takes the keys as a popup opens where it names one (a list), as a dialog names its own.</summary>
    public static readonly AttachedProperty<Control?> FirstKeysProperty = AvaloniaProperty.RegisterAttached<Control, Control?>("FirstKeys", typeof(KeysRule));

    public static Control? GetFirstKeys(Control popup) => popup.GetValue(FirstKeysProperty);

    public static void SetFirstKeys(Control popup, Control? keys) => popup.SetValue(FirstKeysProperty, keys);

    /// <summary>What the rule gives the keys to in <paramref name="root"/>, or null; a named list's own row is
    /// <see cref="Give"/>'s to find.</summary>
    public static Control? Choose(Visual root, Control? named) =>
        named is not null and not ListBox && Takes(named) ? named : FirstField(root) ?? DefaultButton(root) ?? FirstTabStop(root);

    /// <summary>Whether a named list stands where its row takes the keys: shown, its items listed.</summary>
    public static bool Lists(Control? named) => named is ListBox { ItemCount: > 0, IsEffectivelyVisible: true, IsEffectivelyEnabled: true };

    /// <summary>Gives a named list's chosen row the keys as by Tab, its first chosen where none is; what took them, or null.</summary>
    public static Control? HoldRow(ListBox list) =>
        ListKeys.Hold(list, chooseFirst: true, NavigationMethod.Tab) ? TopLevel.GetTopLevel(list)?.FocusManager?.GetFocusedElement() as Control : null;

    /// <summary>A popup's keys as it opens, once it has given them where it chooses: a field it gave them to keeps them as
    /// given; anything else in it takes them again with the ring; and one that gave them nowhere in it is given them by the
    /// rule, a list it names (<see cref="FirstKeysProperty"/>) its chosen row.</summary>
    public static void GiveAsItOpens(Control popup)
    {
        Control? focused = TopLevel.GetTopLevel(popup)?.FocusManager?.GetFocusedElement() as Control;
        Control? named = GetFirstKeys(popup);
        if (focused is not null && (ReferenceEquals(focused, popup) || focused.GetVisualAncestors().Contains(popup)))
        {
            if (focused is not TextBox)
            {
                Give(focused, again: true);
            }
        }
        else if (named is ListBox list && Lists(list))
        {
            HoldRow(list);
        }
        else if (Choose(popup, named) is { } keys)
        {
            Give(keys, again: false);
        }
    }

    /// <summary>Gives a control the keys as by Tab; <paramref name="again"/>, where it has them without the ring, they are let
    /// go of first, as keys given to what has them change nothing.</summary>
    public static bool Give(Control keys, bool again)
    {
        if (again)
        {
            TopLevel.GetTopLevel(keys)?.FocusManager?.Focus(null);
        }
        return keys.Focus(NavigationMethod.Tab);
    }

    /// <summary>The first field in reading order that a person types in (a number box's too), or null: never a drop-down,
    /// whose Enter opens its list where the dialog's Enter presses its default button.</summary>
    public static Control? FirstField(Visual root) => First(root, root.GetVisualDescendants().OfType<TextBox>()
        .Where(box => !box.IsReadOnly && Takes(box) && box.FindAncestorOfType<ComboBox>() is null));

    /// <summary>The button Enter presses, where it shows one it can press.</summary>
    public static Button? DefaultButton(Visual root) => root.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsDefault && Takes(b));

    /// <summary>The first tab stop made in reading order, past a scroller and an empty list, among what stands above the
    /// answers, else the Cancel: never an answer that agrees, as one with no default has none on purpose.</summary>
    public static Control? FirstTabStop(Visual root) => First(root, root.GetVisualDescendants().OfType<Control>()
        .Where(c => Takes(c) && KeyboardNavigation.GetIsTabStop(c) && c.TemplatedParent is null && c is not ScrollViewer and not ItemsControl { ItemCount: 0 }
            && !c.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.FooterBar))))
        ?? root.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsCancel && Takes(b));

    /// <summary>Whether a control can take the keys now.</summary>
    public static bool Takes(Control control) => control.IsEffectivelyVisible && control.IsEffectivelyEnabled && control.Focusable;

    /// <summary>The first of <paramref name="controls"/> as the words of <paramref name="root"/> are read: by line, then along it.</summary>
    private static T? First<T>(Visual root, IEnumerable<T> controls) where T : Control
    {
        double across = root.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft ? -1 : 1;
        return controls.Select(c => (Control: c, At: c.TranslatePoint(default, root) ?? default))
            .OrderBy(c => Math.Round(c.At.Y)).ThenBy(c => c.At.X * across)
            .Select(c => c.Control).FirstOrDefault();
    }
}
