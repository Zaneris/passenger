using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace Passenger.WindowsForms;

/// <summary>Whom an app's threads run as, where it asks that of .NET, which off Windows refuses to have them run as the person signed in.</summary>
[DebuggerNonUserCode]
public static class Principals
{
    /// <summary>Whether the person signed in is told here as on Windows: by Passenger's own System.Security.Principal.Windows, in the place of .NET's.</summary>
    [SupportedOSPlatformGuard("windows")]
    private static bool IsTold => !OperatingSystem.IsWindows() && Assembly.Load("System.Security.Principal.Windows").GetCustomAttribute<AssemblyProductAttribute>()?.Product == "Passenger";

    [InsteadOf(typeof(AppDomain), "SetPrincipalPolicy")]
    public static void SetPrincipalPolicy(AppDomain on, PrincipalPolicy policy)
    {
        if (policy != PrincipalPolicy.WindowsPrincipal || !IsTold)
        {
            on.SetPrincipalPolicy(policy);
            return;
        }
        try
        {
            on.SetThreadPrincipal(new WindowsPrincipal(WindowsIdentity.GetCurrent()));
        }
        catch (SystemException already) when (already is not PlatformNotSupportedException)
        {
            // The app has said itself whom they run as, which goes before the policy on Windows too.
        }
    }
}
