using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Passenger.Editor;

/// <summary>A press taken whole, so nothing under the pointer acts on it, on its release, or on the tap they make: the
/// press is handled, the pointer given to its window until the release, which is taken too. The editor's and the
/// inspector's one way, linked into the inspector, which can reference no project of the IDE's.</summary>
internal sealed class TakenPress : IDisposable
{
    private readonly TopLevel top;
    private readonly MouseButton button;

    private TakenPress(TopLevel top, MouseButton button)
    {
        this.top = top;
        this.button = button;
        top.AddHandler(InputElement.PointerReleasedEvent, Released, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>Takes <paramref name="press"/> whole in <paramref name="top"/>, its window, until the next release.</summary>
    public static TakenPress Take(TopLevel top, PointerPressedEventArgs press)
    {
        press.Handled = true;
        // Taps follow the pointer's capture, whatever handled the press and release.
        press.Pointer.Capture(top);
        return new TakenPress(top, press.Properties.PointerUpdateKind.GetMouseButton());
    }

    /// <summary>Stops waiting for the release, as the next one does either way.</summary>
    public void Dispose() => top.RemoveHandler(InputElement.PointerReleasedEvent, Released);

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        e.Handled |= e.InitialPressMouseButton == button;
        Dispose();
    }
}
