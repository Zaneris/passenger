using System.Runtime.Versioning;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>.NET Framework's runtime told from the libraries a process has loaded.</summary>
[SupportedOSPlatform("windows")]
public class FrameworkRuntimesTests
{
    [Fact]
    public void A_runtime_is_told_from_its_own_library_and_the_folder_it_lies_in() => Cases.Each<(string Library, string? Version)>(
    [
        (@"C:\Windows\Microsoft.NET\Framework\v4.0.30319\clr.dll", "v4.0.30319"),
        (@"c:\windows\microsoft.net\framework64\v2.0.50727\MSCORWKS.DLL", "v2.0.50727"),
        (@"C:\Windows\Microsoft.NET\Framework\v4.0.30319\clrjit.dll", null),
        (@"C:\Program Files\dotnet\shared\Microsoft.NETCore.App\11.0.1\coreclr.dll", null),
        (@"C:\apps\v4\clr.dll", null),
    ], row => Assert.Equal(row.Version, FrameworkRuntimes.VersionOf(row.Library)), row => row.Library);
}
