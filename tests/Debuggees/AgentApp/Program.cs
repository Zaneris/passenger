using Avalonia;
using Avalonia.Headless;

namespace AgentApp;

public static class Program
{
    /// <summary>Headless, so a test's run puts nothing on the screen: an agent sees it through the pictures it draws, and
    /// clicks and types into it through its window's own input. Its popups are windows of their own, as on a desktop.</summary>
    public static int Main(string[] args) => BuildAvaloniaApp()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, OverlayPopups = false })
        .StartWithClassicDesktopLifetime(args);

    /// <summary>The app as Avalonia's previewer makes it, which draws a page of it with no window.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHarfBuzz()
        .WithInterFont();
}
