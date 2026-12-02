using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A picture at a zoom, one piece for every view of one (an image's preview, an SVG's, a test's frame): one picture
/// pixel a unit at 100%, framed, scrolled when larger than its room. Zoom In and Zoom Out go by steps, Actual Size to 100% and Fit
/// Zoom to Window to its room, from <see cref="Tools"/> (with the zoom shown), the keys its owner hands it
/// (<see cref="CommandFor"/>: ⌘= ⌘- ⌘/, Ctrl elsewhere) or the wheel with that modifier. Enlarged, each pixel of a bitmap is
/// a square of its own colour, and a drawing (an SVG's) is drawn again at the zoom; reduced, smoothed. Fitted, it follows
/// its room as that changes, until it is zoomed.</summary>
public sealed class ZoomedPicture : ScrollViewer
{
    /// <summary>The zooms Zoom In and Zoom Out step through.</summary>
    private static readonly double[] Steps = [0.1, 0.25, 0.33, 0.5, 0.67, 0.75, 1, 1.25, 1.5, 2, 3, 4, 6, 8, 12, 16];

    /// <summary>The space around the picture.</summary>
    public const double Gap = Gaps.Wide;

    private readonly Image image = new() { Stretch = Stretch.Fill };
    private readonly TextBlock zoomText = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0) };

    /// <summary>How the zoom follows the room: not at all once zoomed, fitted but never enlarged (a preview's start), or
    /// fitted whole (Fit Zoom to Window).</summary>
    private enum Fitting
    {
        None,
        Down,
        Whole,
    }

    private Fitting fitting;

    /// <summary>The keys of Zoom In, Zoom Out and Actual Size, which their tips name: the command modifier with =, - and /,
    /// which the keypad's +, - and / and Shift held with any of them do too (<see cref="CommandFor"/>).</summary>
    internal static readonly Keystroke ZoomInKey = new(Key.OemPlus, Keystroke.Command);

    /// <inheritdoc cref="ZoomInKey"/>
    internal static readonly Keystroke ZoomOutKey = new(Key.OemMinus, Keystroke.Command);

    /// <inheritdoc cref="ZoomInKey"/>
    internal static readonly Keystroke ActualSizeKey = new(Key.OemQuestion, Keystroke.Command);

    public ZoomedPicture()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Border framed = new()
        {
            BorderThickness = Hairlines.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Gap),
            Child = image,
        };
        framed.Bind(Border.BorderBrushProperty, framed.GetResourceObservable(TokenKeys.Divider));
        Content = framed;
        AddHandler(PointerWheelChangedEvent, OnWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => Refit();
        Tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Gaps.Hair,
            Margin = new Thickness(Gaps.Small, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                ToolButtons.Of(IconKeys.ZoomIn, ActionTips.Named(SharedWords.ZoomIn, KeyWords.Of(ZoomInKey)), ZoomIn),
                ToolButtons.Of(IconKeys.ZoomOut, ActionTips.Named(SharedWords.ZoomOut, KeyWords.Of(ZoomOutKey)), ZoomOut),
                ToolButtons.Of(IconKeys.ActualSize, ActionTips.Named(SharedWords.ActualSize, KeyWords.Of(ActualSizeKey)), () => ZoomTo(1)),
                ToolButtons.Of(IconKeys.ZoomFit, SharedWords.FitZoom, FitToWindow),
                zoomText,
            },
        };
        ZoomTo(1);
    }

    /// <summary>Styled as the ScrollViewer it is.</summary>
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    /// <summary>Its buttons and its zoom, for its owner's bar.</summary>
    public StackPanel Tools { get; }

    /// <summary>The picture shown, at the zoom the one before had, or fitted again while it is fitted.</summary>
    public IImage? Picture
    {
        get => image.Source;
        set
        {
            image.Source = value;
            if (fitting == Fitting.None || !Refit())
            {
                Show(Zoom);
            }
        }
    }

    /// <summary>The zoom the picture is shown at: 1 is one picture pixel a unit.</summary>
    public double Zoom { get; private set; } = 1;

    /// <summary>The size the picture is drawn at, in units.</summary>
    public Size DrawnSize => new(image.Width, image.Height);

    public void ZoomIn() => ZoomTo(StepIn(Zoom));

    public void ZoomOut() => ZoomTo(StepOut(Zoom));

    /// <summary>The step Zoom In takes from a zoom, as every zoomed view steps.</summary>
    internal static double StepIn(double zoom) => Steps.FirstOrDefault(s => s > zoom * 1.001, Steps[^1]);

    /// <summary>The step Zoom Out takes from a zoom, as every zoomed view steps.</summary>
    internal static double StepOut(double zoom) => Steps.LastOrDefault(s => s < zoom / 1.001, Math.Min(zoom, Steps[0]));

    /// <summary>The zoom of the last step, the most any zoomed view enlarges.</summary>
    internal static double Most => Steps[^1];

    /// <summary>The picture at a zoom among the steps' reach; a fit below the first step stays as it is until zoomed in.</summary>
    public void ZoomTo(double zoom)
    {
        fitting = Fitting.None;
        Show(Math.Clamp(zoom, Math.Min(Zoom, Steps[0]), Steps[^1]));
    }

    /// <summary>The zoom at which the whole picture fits its room, kept as the room changes.</summary>
    public void FitToWindow()
    {
        fitting = Fitting.Whole;
        Refit();
    }

    /// <summary>The picture shrunk to fit its room but never enlarged, so a small icon shows as it is, kept as the room
    /// changes until it is zoomed: a preview's start.</summary>
    public void FitDown()
    {
        fitting = Fitting.Down;
        Refit();
    }

    /// <summary>What a key does here (the zoom's keys, with the platform's command modifier), for its owner to run; null
    /// for a key that is not its.</summary>
    public Action? CommandFor(KeyEventArgs e) => ZoomKeyOf(e) switch
    {
        > 0 => ZoomIn,
        < 0 => ZoomOut,
        0 => () => ZoomTo(1),
        null => null,
    };

    /// <summary>Which of the zoom's keys a key is, as every zoomed view takes them: 1 Zoom In, -1 Zoom Out, 0 Actual Size,
    /// null none.</summary>
    internal static int? ZoomKeyOf(KeyEventArgs e)
    {
        if ((e.KeyModifiers & ~KeyModifiers.Shift) != Keystroke.Command)
        {
            return null;
        }
        return e.Key == ZoomInKey.Key || e.Key == Key.Add ? 1
            : e.Key == ZoomOutKey.Key || e.Key == Key.Subtract ? -1
            : e.Key == ActualSizeKey.Key || e.Key == Key.Divide ? 0
            : null;
    }

    /// <summary>The zoom fitted again to the room as it now is, while it is fitted; false while it has no room yet.</summary>
    private bool Refit()
    {
        if (fitting == Fitting.None || Picture is not { } picture || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return false;
        }
        double room = Math.Min((Bounds.Width - (2 * Gap) - 2) / picture.Size.Width, (Bounds.Height - (2 * Gap) - 2) / picture.Size.Height);
        // However large the picture, a fit shows it whole, down to a unit along its longer side where there is no room.
        double least = 1 / Math.Max(1, Math.Max(picture.Size.Width, picture.Size.Height));
        Show(Math.Min(Math.Max(room, least), fitting == Fitting.Down ? 1 : Steps[^1]));
        return true;
    }

    private void Show(double zoom)
    {
        Zoom = zoom;
        if (Picture is { } picture)
        {
            image.Width = picture.Size.Width * Zoom;
            image.Height = picture.Size.Height * Zoom;
        }
        RenderOptions.SetBitmapInterpolationMode(image, Zoom >= 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality);
        ShownWords.SetText(zoomText, Numbers.Percent(Zoom * 100, 0));
    }

    /// <summary>The command modifier with the wheel zooms; the wheel alone scrolls.</summary>
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & Keystroke.Command) == 0 || e.Delta.Y == 0)
        {
            return;
        }
        if (e.Delta.Y > 0)
        {
            ZoomIn();
        }
        else
        {
            ZoomOut();
        }
        e.Handled = true;
    }
}
