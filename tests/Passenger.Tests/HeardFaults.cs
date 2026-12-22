using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace Passenger.Tests;

/// <summary>What a person who hears a window meets go wrong in it: something to press, tick, choose, type in or give the
/// keys that has no name, so only its kind is heard, or that is named by its item's type; a name that says itself twice. A
/// control's template parts are its own to say, as is a list's or a scroll bar's machinery.</summary>
internal static class HeardFaults
{
    /// <summary>The faults of what a screen reader's walk meets in <paramref name="part"/>, each saying what and where; a
    /// control in <paramref name="seen"/> is passed over, those met put there.</summary>
    public static List<string> Of(Control part, string what, HashSet<Control>? seen = null)
    {
        List<string> found = [];
        foreach (AutomationPeer peer in AccessibilityTests.Walk(ControlAutomationPeer.CreatePeerForElement(part)))
        {
            if (peer is not ControlAutomationPeer { Owner: { IsEffectivelyVisible: true } control } || control is TopLevel || Part(control)
                || !peer.IsControlElement() || !Acts(peer) || seen?.Add(control) == false)
            {
                continue;
            }
            string name = peer.GetName();
            string where = $"{what} holds a {peer.GetAutomationControlType()} ({Where(control)})";
            if (string.IsNullOrWhiteSpace(name))
            {
                found.Add($"{where} with no name, so a screen reader says only what kind of control it is");
            }
            else if (control is ContentControl { Content: { } item } && item is not string && (name == item.GetType().ToString() || name.StartsWith($"{item.GetType().Name} {{", StringComparison.Ordinal)))
            {
                found.Add($"{where} named by its item's type, \"{name}\"");
            }
            else if (Twice(name))
            {
                found.Add($"{where} whose name says itself twice, \"{name}\"");
            }
        }
        return found;
    }

    /// <summary>Whether a person does something with what the peer stands for: gives it the keys, presses, ticks, chooses,
    /// sets or opens it.</summary>
    private static bool Acts(AutomationPeer peer) => peer.IsKeyboardFocusable() || peer.GetProvider<IInvokeProvider>() is not null || peer.GetProvider<IToggleProvider>() is not null
        || peer.GetProvider<ISelectionItemProvider>() is not null || peer.GetProvider<IRangeValueProvider>() is not null || peer.GetProvider<IExpandCollapseProvider>() is not null;

    /// <summary>Whether a control is a part of another's template, but a field, which takes its owner's keys, or of a scroll bar.</summary>
    private static bool Part(Control control) => (control.TemplatedParent is not null && control is not TextBox) || control is ScrollBar || control.FindAncestorOfType<ScrollBar>() is not null;

    private static bool Twice(string name)
    {
        string[] parts = name.Split(", ");
        return parts.Length % 2 == 0 && parts.Take(parts.Length / 2).SequenceEqual(parts.Skip(parts.Length / 2));
    }

    /// <summary>Where a control stands: its name or type, in the nearest view of Passenger's that holds it.</summary>
    private static string Where(Control control)
    {
        string own = control.Name is { Length: > 0 } named ? $"{control.GetType().Name} {named}" : control.GetType().Name;
        return control.GetVisualAncestors().OfType<Control>().FirstOrDefault(c => c.GetType().Namespace?.StartsWith("Passenger", StringComparison.Ordinal) == true && c.TemplatedParent is null) is { } holder
            ? $"{own} in {holder.GetType().Name}" : own;
    }
}
