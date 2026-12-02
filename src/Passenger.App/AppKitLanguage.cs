using System.Runtime.Versioning;
using Passenger.Core;

namespace Passenger.App;

/// <summary>macOS's own words in Passenger's windows (the Open and Save panels, the items AppKit adds to its menus) in the
/// language Passenger is read in: AppKit takes its languages once, as the first of its words is asked for, from the
/// process's AppleLanguages, so the language Settings keeps, or the command line's --language, is put in the process's
/// argument domain before AppKit starts. One the command line gives AppKit itself (-AppleLanguages) stays. A change in
/// Settings reaches AppKit at Passenger's next start.</summary>
[SupportedOSPlatform("macos")]
public static class AppKitLanguage
{
    private const string Key = "AppleLanguages";

    /// <summary>AppKit given <paramref name="language"/>'s tag first among its languages, or, for null or a pseudo-locale,
    /// which AppKit has no words of, the system's languages again; nothing where the command line gave AppKit its own.</summary>
    public static void Follow(UiLanguage? language)
    {
        if (Environment.GetCommandLineArgs().Contains("-" + Key, StringComparer.Ordinal))
        {
            return;
        }
        nint pool = MacObjC.BeginPool();
        try
        {
            nint defaults = MacObjC.Send(MacObjC.Class("NSUserDefaults"), MacObjC.Selector("standardUserDefaults"));
            nint argumentDomain = Text("NSArgumentDomain");
            nint given = MacObjC.Send(defaults, MacObjC.Selector("volatileDomainForName:"), argumentDomain);
            nint domain = given == 0 ? MacObjC.Send(MacObjC.Class("NSMutableDictionary"), MacObjC.Selector("new")) : MacObjC.Send(given, MacObjC.Selector("mutableCopy"));
            if (language is { Pseudo: null } chosen)
            {
                MacObjC.Send(domain, MacObjC.Selector("setObject:forKey:"), MacObjC.Send(MacObjC.Class("NSArray"), MacObjC.Selector("arrayWithObject:"), Text(chosen.Tag)), Text(Key));
            }
            else
            {
                MacObjC.Send(domain, MacObjC.Selector("removeObjectForKey:"), Text(Key));
            }
            MacObjC.Send(defaults, MacObjC.Selector("setVolatileDomain:forName:"), domain, argumentDomain);
            MacObjC.Send(domain, MacObjC.Selector("release"));
        }
        finally
        {
            MacObjC.EndPool(pool);
        }
    }

    /// <summary>The tag AppKit reads first among its languages, as the process's defaults give it; null for none.</summary>
    public static string? First()
    {
        nint pool = MacObjC.BeginPool();
        try
        {
            nint defaults = MacObjC.Send(MacObjC.Class("NSUserDefaults"), MacObjC.Selector("standardUserDefaults"));
            nint languages = MacObjC.Send(defaults, MacObjC.Selector("objectForKey:"), Text(Key));
            nint first = languages == 0 ? 0 : MacObjC.Send(languages, MacObjC.Selector("firstObject"));
            return first == 0 ? null : System.Runtime.InteropServices.Marshal.PtrToStringUTF8(MacObjC.Send(first, MacObjC.Selector("UTF8String")));
        }
        finally
        {
            MacObjC.EndPool(pool);
        }
    }

    private static nint Text(string text) => MacObjC.Send(MacObjC.Class("NSString"), MacObjC.Selector("stringWithUTF8String:"), text);
}
