using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Embedding;
using Avalonia.Controls.Embedding.Offscreen;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Surfaces;
using Avalonia.Styling;
using Passenger.Core;

namespace Passenger.App.Showing;

/// <summary>A view of Passenger's own drawn in no window: a root of Avalonia's with no surface and no handle, so the system
/// knows nothing of it, a person's window beside it neither moves nor loses the keys, and the view is styled, laid out and
/// drawn as in a window. In the theme in force, light or dark where asked. A UI-thread object.</summary>
internal sealed class UnseenRoot : IDisposable
{
    private readonly Surfaceless surface = new();
    private readonly EmbeddableControlRoot root;
    private readonly LayoutTransformControl scaled;
    private readonly Control view;
    private readonly double wanted;
    private double scale = 1;
    private Size size;

    /// <param name="ground">What is behind the view, a colour of the theme's.</param>
    public UnseenRoot(Control view, ShownAs how, [IdentifierOf(typeof(TokenKeys))] string ground = TokenKeys.Editor_Background)
    {
        UiThread.Check();
        this.view = view;
        wanted = how.Scale;
        scaled = new LayoutTransformControl { Child = view };
        root = new EmbeddableControlRoot(surface) { Content = scaled };
        if (how.Dark is { } dark)
        {
            root.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
        root.Bind(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty, root.GetResourceObservable(ground));
        root.Bind(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, root.GetResourceObservable(TokenKeys.Text));
        Lay(new Size(1, 1));
        root.Prepare();
    }

    /// <summary>Lays the view out in a room, at as many pixels a unit as asked, or as few as its size takes.</summary>
    public void Lay(Size room)
    {
        size = new Size(Math.Ceiling(Math.Max(1, room.Width)), Math.Ceiling(Math.Max(1, room.Height)));
        scale = ShownPixels.Fitting(size.Width, size.Height, wanted);
        // Scaled by a transform of its own in a bitmap of 96 DPI, as one of more scales what is drawn after a clip twice.
        scaled.LayoutTransform = new ScaleTransform(scale, scale);
        surface.ClientSize = size * scale;
        root.UpdateLayout();
    }

    /// <summary>The view laid out as high as it asks for at a width.</summary>
    public void LayAsHighAsItAsks(double width)
    {
        Lay(new Size(width, 1));
        view.Measure(new Size(width, double.PositiveInfinity));
        double high = view.DesiredSize.Height;
        view.InvalidateMeasure();
        Lay(new Size(width, Math.Min(high, Highest)));
    }

    /// <summary>The highest a view is drawn, what is under it left out.</summary>
    private const double Highest = 30_000;

    public Size Size => size;

    public Control View => view;

    /// <summary>Where a control of the view stands in the picture, in its units; null for one it does not hold.</summary>
    public LookBox? BoxOf(Control part) =>
        part.TranslatePoint(default, view) is { } at ? new LookBox(at.X, at.Y, part.Bounds.Width, part.Bounds.Height) : null;

    /// <summary>The view as laid out, its pixels copied so the rest is read off this thread.</summary>
    public ShownPixels Draw()
    {
        using RenderTargetBitmap drawn = new(new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale))));
        drawn.Render(root);
        return ShownPixels.Of(drawn, scale);
    }

    /// <summary>How long a view has to load what it shows as it is first seen.</summary>
    private static readonly TimeSpan LoadLimit = TimeSpan.FromSeconds(5);

    /// <summary>Waits until the view has loaded what it reads as it comes to be seen: nothing more under way than
    /// <paramref name="before"/> it, a few looks in a row. False where it still reads past the limit.</summary>
    public async Task<bool> LoadedAsync(int before, CancellationToken cancel)
    {
        Deadline limit = Deadline.In(LoadLimit);
        for (int quiet = 0; quiet < 4; )
        {
            if (limit.Passed)
            {
                return false;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(40), cancel);
            await UiThread.InvokeAsync(root.UpdateLayout, Avalonia.Threading.DispatcherPriority.Background);
            quiet = BackgroundWork.Pending <= before ? quiet + 1 : 0;
        }
        return true;
    }

    /// <summary>Waits until nothing the view asked for is under way, what lands laid out: a picture's decode, a diagram's
    /// drawing. <paramref name="asked"/> is all it asked for so far, as it stands at each look.</summary>
    public async Task SettleAsync(IReadOnlyCollection<Task> asked, CancellationToken cancel)
    {
        while (asked.Where(t => !t.IsCompleted).ToArray() is { Length: > 0 } waiting)
        {
            await Task.WhenAll(waiting).WaitAsync(cancel);
            // After what waited for the same answers in the view, which is queued before this.
            await UiThread.InvokeAsync(root.UpdateLayout, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    public void Dispose()
    {
        scaled.Child = null;
        root.Dispose();
    }

    /// <summary>What stands for the window: a size alone.</summary>
    private sealed class Surfaceless : OffscreenTopLevelImplBase
    {
        public override IPlatformRenderSurface[] Surfaces => [];

        // Asked for only as input comes, and none ever does.
        public override IMouseDevice MouseDevice => null!;
    }
}
