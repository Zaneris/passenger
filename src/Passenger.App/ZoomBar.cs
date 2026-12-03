using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A view shown at a zoom (a picture's, a schema's diagram, the dependency map), as its zoom bar and keys act on it.</summary>
public interface IZoomed
{
    /// <summary>The zoom it is shown at: 1 is a unit of what it shows a unit.</summary>
    double Zoom { get; }

    void ZoomIn();

    void ZoomOut();

    /// <summary>To 100%.</summary>
    void ActualSize();

    /// <summary>The zoom at which the whole of what it shows fits its room.</summary>
    void Fit();

    /// <summary>Raised as its zoom changes.</summary>
    event EventHandler? Zoomed;
}

/// <summary>Every zoomed view's one zoom bar and one handler of its keys: Zoom In, Zoom Out, Actual Size and Fit Zoom to
/// Window, each naming its keys in its tip, with the zoom shown after them as it changes (<see cref="Of"/>, or its
/// <see cref="Parts"/> in a bar that wraps them); the command
/// modifier with =, - and /, the keypad's +, - and / and Shift held with any of them too (<see cref="CommandFor"/>), however
/// the view takes the keys. UiRulesTests fails a zoom's button or key read anywhere else.</summary>
public static class ZoomBar
{
    /// <summary>The keys of Zoom In, Zoom Out and Actual Size, which their tips name.</summary>
    internal static readonly Keystroke ZoomInKey = new(Key.OemPlus, Keystroke.Command);

    /// <inheritdoc cref="ZoomInKey"/>
    internal static readonly Keystroke ZoomOutKey = new(Key.OemMinus, Keystroke.Command);

    /// <inheritdoc cref="ZoomInKey"/>
    internal static readonly Keystroke ActualSizeKey = new(Key.OemQuestion, Keystroke.Command);

    /// <summary>The zoom bar of a view, for its owner's bar: its buttons and the zoom it is shown at, side by side.</summary>
    public static StackPanel Of(IZoomed zoomed)
    {
        StackPanel bar = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.AddRange(Parts(zoomed));
        return bar;
    }

    /// <summary>The zoom bar's parts, each its own, for a bar that wraps its parts in a narrow window (<see cref="ToolFlow"/>).</summary>
    public static Control[] Parts(IZoomed zoomed)
    {
        TextBlock shown = new() { Name = "ZoomShown", Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0) };
        void Show() => ShownWords.SetText(shown, Numbers.Percent(zoomed.Zoom * 100, 0));
        zoomed.Zoomed += (_, _) => Show();
        Show();
        return
        [
            ToolButtons.Of(IconKeys.ZoomIn, ActionTips.Named(SharedWords.ZoomIn, KeyWords.Of(ZoomInKey)), zoomed.ZoomIn),
            ToolButtons.Of(IconKeys.ZoomOut, ActionTips.Named(SharedWords.ZoomOut, KeyWords.Of(ZoomOutKey)), zoomed.ZoomOut),
            ToolButtons.Of(IconKeys.ActualSize, ActionTips.Named(SharedWords.ActualSize, KeyWords.Of(ActualSizeKey)), zoomed.ActualSize),
            ToolButtons.Of(IconKeys.ZoomFit, SharedWords.FitZoom, zoomed.Fit),
            shown,
        ];
    }

    /// <summary>What a key does to a zoomed view (the zoom's keys, with the platform's command modifier), for its owner to
    /// run; null for a key that is not the zoom's.</summary>
    public static Action? CommandFor(IZoomed zoomed, KeyEventArgs e)
    {
        if ((e.KeyModifiers & ~KeyModifiers.Shift) != Keystroke.Command)
        {
            return null;
        }
        return e.Key == ZoomInKey.Key || e.Key == Key.Add ? zoomed.ZoomIn
            : e.Key == ZoomOutKey.Key || e.Key == Key.Subtract ? zoomed.ZoomOut
            : e.Key == ActualSizeKey.Key || e.Key == Key.Divide ? zoomed.ActualSize
            : null;
    }
}
