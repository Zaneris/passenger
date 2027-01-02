using System.Reflection;
using Avalonia.Threading;
using Passenger.App;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>The app's picture in a Mac's Dock and in its switcher. macOS takes that from the app's bundle, and shows a bare program, as Run and dotnet run start one, as a black "exec".</summary>
internal static class DockIcon
{
    /// <summary>Gives the Dock the picture a published one of the app has; an app in a bundle keeps that's. It is made apart, as macOS takes a moment for it.</summary>
    public static void Show()
    {
        if (Environment.ProcessPath is { } program && !IsInBundle(program))
        {
            Unawaited.Observe(Task.Run(ShowAsync));
        }
    }

    private static async Task ShowAsync()
    {
        try
        {
            byte[] picture = MacAppIcon.Of(Own());
            await Dispatcher.UIThread.InvokeAsync(() => Give(picture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Failures.Tell($"the Dock has no icon of this app's: {e.Message}");
        }
    }

    private static bool IsInBundle(string program) => program.Contains(".app/Contents/MacOS/", StringComparison.Ordinal);

    private static unsafe void Give(byte[] picture)
    {
        nint pool = MacObjC.PoolPush();
        fixed (byte* bytes = picture)
        {
            nint data = MacObjC.Send(MacObjC.Class("NSData"), MacObjC.Selector("dataWithBytes:length:"), (nint)bytes, picture.Length);
            nint image = MacObjC.Send(MacObjC.Send(MacObjC.Send(MacObjC.Class("NSImage"), MacObjC.Selector("alloc")), MacObjC.Selector("initWithData:"), data), MacObjC.Selector("autorelease"));
            if (image != 0)
            {
                // NSSize is two doubles, as a point is.
                MacObjC.Send(image, MacObjC.Selector("setSize:"), new MacObjC.CGPoint(MacAppIcon.Points, MacAppIcon.Points));
                MacObjC.Send(MacObjC.Send(MacObjC.Class("NSApplication"), MacObjC.Selector("sharedApplication")), MacObjC.Selector("setApplicationIconImage:"), image);
            }
        }
        MacObjC.PoolPop(pool);
    }

    private static byte[]? Own()
    {
        if (Assembly.GetEntryAssembly()?.Location is not { Length: > 0 } app)
        {
            return null;
        }
        using FileStream file = File.OpenRead(app);
        return ProgramIcon.Of(file);
    }
}
