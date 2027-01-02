using System.Reflection;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>The package that links an app published with native AOT on Windows, in the place of Visual Studio's C++ tools
/// (src/Passenger.AotLinker), as Passenger adds it to a project.</summary>
public static class AotLinkerPackage
{
    public const string Id = "Passenger.AotLinker";

    /// <summary>The oldest .NET whose apps it links.</summary>
    private const int Oldest = 10;

    /// <summary>The version this build of Passenger goes with.</summary>
    public static readonly string Version = typeof(AotLinkerPackage).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(said => said.Key == "AotLinkerVersion").Value!;

    /// <summary>Whether it links apps of a target framework ("net11.0-windows") for a system ("win-x64").</summary>
    public static bool Links(string framework, string runtime) => FrameworkNames.VersionOf(framework)?.Major >= Oldest && runtime is "win-x64" or "win-arm64";

    /// <summary>Whether a project names it: by a project it references it has no part in the publish.</summary>
    public static bool IsIn(ProjectModel project) => project.Evaluated?.Dependencies.Any(d => d.Packages.Any(p => p.Name.Equals(Id, StringComparison.OrdinalIgnoreCase))) == true;
}
