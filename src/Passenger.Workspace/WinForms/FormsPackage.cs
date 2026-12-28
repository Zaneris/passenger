using System.Reflection;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>The package that has a Windows Forms app run on macOS and Linux (src/Passenger.FormsPackage), as Passenger adds it to
/// a project: it goes into the app's own project, which then says that it is built on any system (EnableWindowsTargeting), as
/// the SDK asks that before it reads a package.</summary>
public static class FormsPackage
{
    public const string Id = "Passenger.WindowsForms";

    /// <summary>The version this build of Passenger goes with.</summary>
    public static readonly string Version = Said("FormsPackageVersion");

    /// <summary>The .NETs whose Windows Forms it has ("10.0"), the oldest first: an app for another runs on Windows alone.</summary>
    public static readonly IReadOnlyList<string> Dotnets = Said("FormsPackageDotnets").Split(' ');

    /// <summary>The oldest of them as a person says it ("10").</summary>
    public static string Oldest => Dotnets[0].Split('.')[0];

    /// <summary>The newest.</summary>
    public static string Newest => Dotnets[^1].Split('.')[0];

    /// <summary>Whether it runs apps built for a target framework, a template's ("net11.0") or a project's ("net11.0-windows").</summary>
    public static bool Serves(string framework) => Dotnets.Contains(FrameworkNames.VersionOf(framework)?.ToString(2));

    public static bool Is(string id) => id.Equals(Id, StringComparison.OrdinalIgnoreCase);

    private static string Said(string key) => typeof(FormsPackage).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(said => said.Key == key).Value!;
}
