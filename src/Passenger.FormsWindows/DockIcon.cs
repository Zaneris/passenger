using System.Reflection;
using Passenger.App;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>The app's picture in a Mac's Dock and in its switcher. macOS takes that from the app's bundle, and shows a bare program, as Run and dotnet run start one, as a black "exec".</summary>
internal static unsafe class DockIcon
{
    /// <summary>Gives the Dock the app's own icon, or the one macOS has for an app without, as a published one of it is shown; an app in a bundle keeps that's.</summary>
    public static void Show()
    {
        if (Environment.ProcessPath is not { } program || IsInBundle(program))
        {
            return;
        }
        nint pool = MacObjC.PoolPush();
        try
        {
            nint shown = Own() is { } own ? Image(own) : 0;
            shown = shown != 0 ? shown : MacObjC.Send(MacObjC.Send(MacObjC.Class("NSWorkspace"), MacObjC.Selector("sharedWorkspace")), MacObjC.Selector("iconForFileType:"), MacObjC.Send(MacObjC.Class("NSString"), MacObjC.Selector("stringWithUTF8String:"), "app"));
            MacObjC.Send(MacObjC.Send(MacObjC.Class("NSApplication"), MacObjC.Selector("sharedApplication")), MacObjC.Selector("setApplicationIconImage:"), shown);
        }
        finally
        {
            MacObjC.PoolPop(pool);
        }
    }

    private static bool IsInBundle(string program) => program.Contains(".app/Contents/MacOS/", StringComparison.Ordinal);

    private static nint Image(byte[] icon)
    {
        fixed (byte* bytes = icon)
        {
            nint data = MacObjC.Send(MacObjC.Class("NSData"), MacObjC.Selector("dataWithBytes:length:"), (nint)bytes, icon.Length);
            return MacObjC.Send(MacObjC.Send(MacObjC.Send(MacObjC.Class("NSImage"), MacObjC.Selector("alloc")), MacObjC.Selector("initWithData:"), data), MacObjC.Selector("autorelease"));
        }
    }

    private static byte[]? Own()
    {
        if (Assembly.GetEntryAssembly()?.Location is not { Length: > 0 } app)
        {
            return null;
        }
        try
        {
            using FileStream file = File.OpenRead(app);
            return ProgramIcon.Of(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
