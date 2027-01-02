using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.System.Com;

// It runs only where Windows' functions are answered, by whoever loads it by its name: what its types say they need is there.
[assembly: SupportedOSPlatform("windows6.1")]

namespace Passenger.FormsBrowser;

/// <summary>Where the host has a browser made: by its name alone, as it is loaded only once a program shows a page.</summary>
public static unsafe class Browsers
{
    /// <summary>A browser as one of COM's objects, which the caller lets go of.</summary>
    public static nint Make() => (nint)ComHelpers.GetComPointer<IUnknown>(new Browser());

    /// <summary>What stands in a form for an ActiveX control that isn't there, by its class.</summary>
    public static nint StandIn(Guid which) => (nint)ComHelpers.GetComPointer<IUnknown>(new Absent(which));
}
