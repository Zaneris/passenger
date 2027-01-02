using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Passenger.App;

/// <summary>A part hidden and shown again keeps its place in the tree a screen reader walks, once for every control (Find's
/// bar, a banner, a list's row used again). Avalonia's peer of a control hidden as its parent's list was read is told it has
/// no parent, and takes that for read as the control shows, until the parent's list is read again: what stands in the part
/// then leads to no window, so a system asked for the element with the keys answers with none.</summary>
internal static class PeerPlaces
{
    public static void Install() => Visual.IsVisibleProperty.Changed.AddClassHandler<Control>((control, e) =>
    {
        // Only where a reader met it: asking for a peer makes none.
        if (e.NewValue is true && ControlAutomationPeer.FromElement(control) is ControlAutomationPeer peer)
        {
            InvalidateParent(peer);
        }
    });

    /// <summary>Has a peer ask for its parent again, as Avalonia's own does where its control moves to another.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "InvalidateParent")]
    private static extern void InvalidateParent(ControlAutomationPeer peer);
}
