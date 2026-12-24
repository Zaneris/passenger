using Avalonia;
using Avalonia.Threading;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Begins to show a program's windows, before it makes its first.</summary>
public static class Starting
{
    /// <summary>Shows them from now on, their loop on a thread of its own that ends with the program.</summary>
    public static void Start() => Start(builder => OperatingSystem.IsMacOS() ? builder.UseAvaloniaNative() : builder.UseX11().With(X11()));

    /// <summary>X11's options: where a window is drawn without a GPU, its framebuffer is kept from frame to frame, so a frame draws
    /// what changed and copies no whole window, as the IDE's own windows do.</summary>
    private static X11PlatformOptions X11() => new() { UseRetainedFramebuffer = true };

    /// <summary><see cref="Start()"/> on a platform of the caller's.</summary>
    internal static void Start(Func<AppBuilder, AppBuilder> platform, bool hasPopups = true)
    {
        using ManualResetEventSlim ready = new();
        Exception? failed = null;
        Thread loop = new(() =>
        {
            try
            {
                Serve(platform, hasPopups, ready.Set);
            }
            catch (Exception failure) when (!ready.IsSet)
            {
                failed = failure;
                ready.Set();
            }
        }) { IsBackground = true, Name = "Windows" };
        loop.Start();
        ready.Wait();
        if (failed is not null)
        {
            throw new InvalidOperationException("no window can be shown", failed);
        }
    }

    /// <summary>Runs the windows' loop on the calling thread, for as long as the program runs; ready is told once windows can be shown.</summary>
    internal static void Serve(Func<AppBuilder, AppBuilder> platform, bool hasPopups, Action ready)
    {
        platform(AppBuilder.Configure<FormsApplication>().UseSkia().UseHarfBuzz()).SetupWithoutStarting();
        Dispatcher.UIThread.UnhandledException += (_, thrown) =>
        {
            Failures.Of("the windows' loop", thrown.Exception);
            thrown.Handled = true;
        };
        AvaloniaWindows.Take(hasPopups);
        ready();
        Dispatcher.UIThread.MainLoop(CancellationToken.None);
    }
}
