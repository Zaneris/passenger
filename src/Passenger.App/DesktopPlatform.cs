using Avalonia;

namespace Passenger.App;

/// <summary>The platform a person's Passenger draws its windows on: the system's own, as Avalonia detects it, with the
/// options its windows take on X11 (<see cref="X11"/>). Every AppBuilder that shows a window takes it, as one nobody sees
/// takes <see cref="HeadlessPlatform"/>.</summary>
public static class DesktopPlatform
{
    public static AppBuilder UseDesktopPlatform(this AppBuilder builder) => builder.UsePlatformDetect().With(X11());

    /// <summary>X11's options: a window extended into its frame, for the merged title bar (TitleBars), and on the software
    /// path each window's framebuffer kept from frame to frame, a bitmap of the window's size in pixels, so a frame draws
    /// only what changed and allocates no framebuffer of its own.</summary>
    public static X11PlatformOptions X11() =>
#pragma warning disable AVALONIA_X11_CSD // X11 extends a window into its frame only with this on: the merged title bar (TitleBars).
        new() { EnableDrawnDecorations = true, UseRetainedFramebuffer = true };
#pragma warning restore AVALONIA_X11_CSD
}
