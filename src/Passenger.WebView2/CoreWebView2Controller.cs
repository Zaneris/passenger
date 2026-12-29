using System.Drawing;
using Passenger.WebPages;

namespace Microsoft.Web.WebView2.Core;

/// <summary>Where a page lies in a program's window, whether it shows, how large it is drawn, and whether the keys are its own.</summary>
public partial class CoreWebView2Controller
{
    private readonly IWebPage page;
    private Rectangle bounds;
    private bool isVisible = true;
    private nint parent;
    private double zoom = 1;
    private bool isClosed;

    internal CoreWebView2Controller(CoreWebView2Environment environment, nint parent, CoreWebView2ControllerOptions options)
    {
        this.parent = parent;
        CoreWebView2 = new CoreWebView2(environment, new CoreWebView2Profile(options), Focused);
        page = environment.Browser.Make(parent, CoreWebView2);
        CoreWebView2.Begins(page);
    }

    public Rectangle Bounds
    {
        get => bounds;
        set
        {
            bounds = value;
            Place();
        }
    }

    public bool IsVisible
    {
        get => isVisible;
        set
        {
            isVisible = value;
            Place();
        }
    }

    public nint ParentWindow
    {
        get => parent;
        set
        {
            parent = value;
            Place();
        }
    }

    public double ZoomFactor
    {
        get => zoom;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            if (zoom == value)
            {
                return;
            }
            zoom = value;
            page.Zoom(value);
        }
    }

    public Color DefaultBackgroundColor { get; set; } = Color.White;

    public CoreWebView2BoundsMode BoundsMode { get; set; }

    public double RasterizationScale { get; set; } = 1;

    public bool ShouldDetectMonitorScaleChanges { get; set; } = true;

    public bool AllowExternalDrop { get; set; } = true;

    public CoreWebView2 CoreWebView2 { get; }

    /// <summary>A key goes to the page alone here, so a program is never asked about one.</summary>
    public event EventHandler<CoreWebView2AcceleratorKeyPressedEventArgs> AcceleratorKeyPressed { add { } remove { } }

    internal event EventHandler<CoreWebView2PrivateKeyPressedEventArgs> KeyPressed { add { } remove { } }

    /// <summary>Whether the mouse goes through the page to the program's window, which none of the system's lets it.</summary>
    internal bool IsBrowserHitTransparent => false;

    public event EventHandler<object>? GotFocus;

    public event EventHandler<object>? LostFocus;

    public event EventHandler<CoreWebView2MoveFocusRequestedEventArgs> MoveFocusRequested { add { } remove { } }

    /// <summary>The person's own zooming, which nothing here has: a program that sets the factor isn't told of it.</summary>
    public event EventHandler<object> ZoomFactorChanged { add { } remove { } }

    public event EventHandler<object> RasterizationScaleChanged { add { } remove { } }

    public void SetBoundsAndZoomFactor(Rectangle Bounds, double ZoomFactor) => (this.Bounds, this.ZoomFactor) = (Bounds, ZoomFactor);

    public void MoveFocus(CoreWebView2MoveFocusReason reason) => page.Focus();

    public void NotifyParentWindowPositionChanged()
    {
    }

    public void Close()
    {
        if (!isClosed)
        {
            isClosed = true;
            CoreWebView2.Close();
            page.End();
        }
    }

    private void Place()
    {
        if (!isClosed)
        {
            page.Place(parent, bounds, isVisible);
        }
    }

    private void Focused(bool isIn) => (isIn ? GotFocus : LostFocus)?.Invoke(this, null!);
}

/// <summary>A key as Microsoft's control hears of it before the page does.</summary>
internal sealed class CoreWebView2PrivateKeyPressedEventArgs : EventArgs
{
    internal CoreWebView2KeyEventKind KeyEventKind => default;

    internal uint VirtualKey => 0;

    internal bool Handled { get; set; }
}

/// <summary>A page a program draws among pictures of its own, which nobody makes here: the environment refuses it.</summary>
public partial class CoreWebView2CompositionController
{
    internal CoreWebView2CompositionController(CoreWebView2Environment environment, nint parent, CoreWebView2ControllerOptions options) : base(environment, parent, options)
    {
    }
}
