using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App.Settings;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The toolbar as the window's title bar (<see cref="TitleBars"/> says where): the window extends into its
/// frame, the bar's empty space (its row's too, where it stands in one under it) moves it and a double click maximizes it,
/// and what is on the bar keeps its own clicks.
/// Windows is told which part is which by roles (<see cref="WindowDecorationProperties"/>), so its own move, snap,
/// double click, window menu and the maximize button's snap layouts work on them; macOS's traffic lights stand at the
/// bar's left, and Windows' and Linux's buttons are the bar's own at its right. The window's title is still set for the
/// taskbar, Alt+Tab and Mission Control; the bar draws none.</summary>
public partial class MainWindow
{
    /// <summary>macOS's own buttons, kept in the middle of the bar; null before the window is on macOS's screen, and for one that
    /// never is, which counts on them as they are drawn for a screenshot (<see cref="TrafficLights"/>).</summary>
    private MacWindowButtons? macButtons;

    /// <summary>The bar's height in the system's points, which macOS draws its buttons in whatever the display scale.</summary>
    private double BarPoints => Toolbar.Height * settingsStore.Effective.DisplayScale;

    /// <summary>The traffic lights' room in the bar's units: to past where the last one stands, its points whole below a display
    /// scale of 100%, grown with the bar above it.</summary>
    private double TrafficLightsRoom =>
        ((macButtons is { Right: > 0 and var right } ? right : TrafficLights.Button(2, BarPoints).Right) + Gaps.Tight) / Math.Min(1, settingsStore.Effective.DisplayScale);

    /// <summary>Linux's edge round a window that draws its own frame, inside the resize grips' width.</summary>
    private const double LinuxEdge = 1;

    private IDisposable? background;

    /// <summary>Whether the toolbar is the window's title bar.</summary>
    public bool TitleBarMerged { get; private set; }

    /// <summary>Window moves the bar's empty space started, counted, since the headless platform moves no
    /// window.</summary>
    public int MovesStarted { get; private set; }

    private void AddTitleBar()
    {
        WindowDecorationsTheme = (ControlTheme)Resources["TitleBarDecorations"]!;
        MergeTitleBar(TitleBars.Merged(settings));
        Opened += (_, _) =>
        {
            macButtons ??= MacWindowButtons.Of(this);
            macButtons?.Moved += (_, _) => LayOutTitleBar();
            PlaceMacButtons();
        };
        Closed += (_, _) => macButtons?.Dispose();
        // Its badge's letters come first on its face, its name being what a screen reader should say.
        AutomationProperties.SetLabeledBy(ProjectButton, ProjectName);
    }

    /// <summary>The toolbar becomes the title bar, or the system's comes back over it (Linux's setting changed).</summary>
    private void MergeTitleBar(bool merged)
    {
        TitleBarMerged = merged;
        ExtendClientAreaToDecorationsHint = merged;
        ExtendClientAreaTitleBarHeightHint = merged ? Toolbar.Height * settings.DisplayScale : -1;
        // Windows handles a caption's press itself; X11 would take it first, so Linux's goes through OnToolbarPressed.
        foreach (Border bar in (Border[])[Toolbar, ToolRow])
        {
            WindowDecorationProperties.SetElementRole(bar, merged && OperatingSystem.IsWindows() ? WindowDecorationsElementRole.TitleBar : WindowDecorationsElementRole.None);
        }
        // What shows of the window round its content: Linux's edge where Passenger draws the frame.
        background?.Dispose();
        background = this.Bind(BackgroundProperty, this.GetResourceObservable(merged && TitleBars.Offered ? TokenKeys.WindowEdge : TokenKeys.Editor_Background));
        LayOutTitleBar();
    }

    private void PlaceMacButtons()
    {
        if (ShowsTrafficLights)
        {
            macButtons?.Place(BarPoints);
        }
    }

    private void FollowTitleBar(AppSettings next)
    {
        if (TitleBars.Merged(next) != TitleBarMerged)
        {
            MergeTitleBar(!TitleBarMerged);
        }
        ExtendClientAreaTitleBarHeightHint = TitleBarMerged ? Toolbar.Height * next.DisplayScale : -1;
        LayOutTitleBar();
    }

    /// <summary>Whether macOS's traffic lights stand on the bar: but in full screen, where macOS hides them.</summary>
    private bool ShowsTrafficLights => TitleBarMerged && OperatingSystem.IsMacOS() && WindowState != WindowState.FullScreen;

    /// <summary>The bar as the window stands: the traffic lights' room but in full screen, where macOS hides them; the
    /// window's buttons but in full screen; the restore glyph while maximized; Linux's edge while the window has a frame.</summary>
    private void LayOutTitleBar()
    {
        PlaceMacButtons();
        bool fullScreen = WindowState == WindowState.FullScreen;
        WindowButtons.IsVisible = TitleBarMerged && !OperatingSystem.IsMacOS() && !fullScreen;
        // With the row on it Settings stands over the tabs along the window's right edge, what is before it ending where the panels do.
        bool rowInBar = ToolbarInRow && SystemMenuBar;
        ToolbarContent.Margin = new Thickness(ShowsTrafficLights ? TrafficLightsRoom + (rowInBar ? Gaps.Small : 0) : Gaps.Normal, 0,
            WindowButtons.IsVisible ? 0 : rowInBar ? Gaps.Hair : Gaps.Normal, 0);
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeGlyph.Data = Geometry.Parse(maximized ? "M0.5,2.5 H7.5 V9.5 H0.5 Z M2.5,2.5 V0.5 H9.5 V7.5 H7.5" : "M0.5,0.5 H9.5 V9.5 H0.5 Z");
        MaximizeButton[ShownWords.NameProperty] = maximized ? WindowWords.Restore : WindowWords.Maximize;
        bool framed = TitleBarMerged && TitleBars.Offered && !maximized && !fullScreen;
        Root.Margin = new Thickness(framed ? LinuxEdge : 0);
    }

    /// <summary>macOS's traffic lights drawn into the window where macOS draws them, at the system's scale whatever the
    /// display scale, for a screenshot (<c>--window-buttons</c>), since the headless platform draws no system chrome; false
    /// where there are none to draw: Windows' and Linux's are the bar's own, and full screen hides macOS's.</summary>
    public bool DrawTrafficLights()
    {
        if (!ShowsTrafficLights)
        {
            return false;
        }
        double scale = settingsStore.Effective.DisplayScale;
        Root.Children.Add(new TrafficLights(BarPoints) { RenderTransform = new ScaleTransform(1 / scale, 1 / scale), RenderTransformOrigin = RelativePoint.TopLeft });
        return true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty)
        {
            LayOutTitleBar();
        }
    }

    /// <summary>Right presses on the bar's empty space that asked the system for its window menu, counted.</summary>
    public int WindowMenusAsked { get; private set; }

    /// <summary>A press on the empty space of the bar, or of the toolbar's row under it, moves the window, a double click does
    /// what the system's title bar's does, and a right click shows the system's window menu, as on its own title bar: on
    /// Linux asked of the window manager, on Windows opened as the button is let go over the caption the bars are to it. A
    /// left press on Windows never comes here: Windows takes it as its own caption's.</summary>
    private void OnToolbarPressed(object? sender, PointerPressedEventArgs e)
    {
        PointerPointProperties pressed = e.GetCurrentPoint(this).Properties;
        if (!TitleBarMerged || HeldByBar(e.Source as Visual))
        {
            return;
        }
        if (!OperatingSystem.IsMacOS() && pressed.IsRightButtonPressed)
        {
            WindowMenusAsked++;
            if (TryGetPlatformHandle() is { HandleDescriptor: "XID" } handle)
            {
                TitleBars.ShowWindowMenu(handle.Handle, this.PointToScreen(e.GetPosition(this)));
            }
            else if (OperatingSystem.IsWindows())
            {
                // While the press holds the pointer its release comes to the window's inside, never to the caption.
                e.Pointer.Capture(null);
            }
            e.Handled = true;
            return;
        }
        if (!pressed.IsLeftButtonPressed)
        {
            return;
        }
        if (e.ClickCount == 2)
        {
            if (TitleBars.DoubleClicked(WindowState) is { } next)
            {
                WindowState = next;
            }
            return;
        }
        MovesStarted++;
        BeginMoveDrag(e);
    }

    /// <summary>Whether a press came to what stands on a bar, by the roles Windows is told, rather than to its empty space.</summary>
    private static bool HeldByBar(Visual? pressed) =>
        pressed?.GetSelfAndVisualAncestors().Any(v => WindowDecorationProperties.GetElementRole(v) == WindowDecorationsElementRole.User) == true;

    private void OnMinimizeClicked(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClicked(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClicked(object? sender, RoutedEventArgs e) => Close();
}
