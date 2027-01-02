using System.Runtime.InteropServices;
using Passenger.App;
using Passenger.WindowsForms.Build;

namespace Passenger.FormsWindows;

/// <summary>An app's icon as macOS shows that of an app in a bundle: in the shape and size all have there, on a plate where it lets the ground through, by whatever this macOS does to them. It alone
/// knows that, and is asked with a small bundle that has the icon a publish writes.</summary>
internal static unsafe class MacAppIcon
{
    /// <summary>How large it stands at most, in points: each has two pixels on most screens.</summary>
    public const double Points = 512;

    /// <summary>The picture as a .png.</summary>
    /// <param name="icon">The app's .ico; an app without one, or whose can't be read, is shown as macOS shows any such.</param>
    public static byte[] Of(byte[]? icon)
    {
        string folder = Directory.CreateTempSubdirectory("app-icon-").FullName;
        nint pool = MacObjC.PoolPush();
        try
        {
            return Shown(Bundle(folder, icon is null ? null : IconPictures.Of(icon)));
        }
        finally
        {
            MacObjC.PoolPop(pool);
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A bundle macOS would start: one without a program is shown crossed out.</summary>
    private static string Bundle(string folder, IconPictures? icon)
    {
        const string Program = "app", Icon = "app.icns";
        string bundle = Path.Combine(folder, "App.app"), contents = Path.Combine(bundle, "Contents"), programs = Path.Combine(contents, "MacOS"), resources = Path.Combine(contents, "Resources"), program = Path.Combine(programs, Program);
        Directory.CreateDirectory(programs);
        Directory.CreateDirectory(resources);
        File.WriteAllText(program, "#!/bin/sh\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        if (icon is not null)
        {
            File.WriteAllBytes(Path.Combine(resources, Icon), icon.Icns());
        }
        File.WriteAllText(Path.Combine(contents, "Info.plist"), $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict><key>CFBundlePackageType</key><string>APPL</string><key>CFBundleExecutable</key><string>{Program}</string>{(icon is null ? string.Empty : $"<key>CFBundleIconFile</key><string>{Icon}</string>")}</dict></plist>

            """);
        return bundle;
    }

    private static byte[] Shown(string bundle)
    {
        const nint Png = 4;
        nint icon = MacObjC.Send(MacObjC.Send(MacObjC.Class("NSWorkspace"), MacObjC.Selector("sharedWorkspace")), MacObjC.Selector("iconForFile:"), MacObjC.Send(MacObjC.Class("NSString"), MacObjC.Selector("stringWithUTF8String:"), bundle));
        MacObjC.CGRect largest = new(0, 0, Points, Points);
        nint drawn = MacObjC.Send(icon, MacObjC.Selector("CGImageForProposedRect:context:hints:"), (nint)(&largest), 0, 0);
        nint bitmap = MacObjC.Send(MacObjC.Send(MacObjC.Send(MacObjC.Class("NSBitmapImageRep"), MacObjC.Selector("alloc")), MacObjC.Selector("initWithCGImage:"), drawn), MacObjC.Selector("autorelease"));
        nint data = MacObjC.Send(bitmap, MacObjC.Selector("representationUsingType:properties:"), Png, MacObjC.Send(MacObjC.Class("NSDictionary"), MacObjC.Selector("dictionary")));
        byte[] png = new byte[(int)MacObjC.Send(data, MacObjC.Selector("length"))];
        if (png.Length > 0)
        {
            Marshal.Copy(MacObjC.Send(data, MacObjC.Selector("bytes")), png, 0, png.Length);
        }
        return png;
    }
}
