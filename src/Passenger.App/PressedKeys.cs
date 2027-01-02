using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace Passenger.App;

/// <summary>A press of the mouse in the IDE's window leaves the keys where the person has them, in the code, the terminal or
/// a console, on every button, a splitter's edge and what stands for a button (<see cref="LeavesKeysProperty"/>): what is
/// typed next goes on there, and a Space or Enter never presses it again. Tab still reaches it, and what a press opens to
/// be typed in, a field or a tool window, is given the keys by what opens it. A check box and a radio button are fields,
/// which take them; and a dialog's buttons do, where Tab goes on from the one pressed.</summary>
public static class PressedKeys
{
    /// <summary>Marks a control that is no button of Avalonia's but is pressed as one (a tool window's tab).</summary>
    public static readonly AttachedProperty<bool> LeavesKeysProperty = AvaloniaProperty.RegisterAttached<Control, bool>("LeavesKeys", typeof(PressedKeys));

    /// <summary>Whether a press on a control leaves the keys where they are.</summary>
    public static bool Leaves(Control control) => (control is GridSplitter or Button and not (CheckBox or RadioButton) || control.GetValue(LeavesKeysProperty))
        && TopLevel.GetTopLevel(control) is MainWindow or Docking.FloatWindow;

    /// <summary>The process's one rule for every press, added once.</summary>
    public static void Install() => InputElement.GettingFocusEvent.AddClassHandler<Control>((control, e) =>
    {
        if (e.NavigationMethod == NavigationMethod.Pointer && e.NewFocusedElement == control && Leaves(control))
        {
            e.TryCancel();
        }
    }, handledEventsToo: true);
}
