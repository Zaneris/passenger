using System.Reflection;

namespace Passenger.Workspace.WinForms;

/// <summary>The package that has a Windows Forms app run on macOS and Linux (src/Passenger.FormsPackage), as Passenger adds it to
/// a project: it goes into the app's own project, which then says that it is built on any system (EnableWindowsTargeting), as
/// the SDK asks that before it reads a package.</summary>
public static class FormsPackage
{
    public const string Id = "Passenger.WindowsForms";

    /// <summary>The version this build of Passenger goes with.</summary>
    public static readonly string Version = Said("FormsPackageVersion");

    /// <summary>The .NET whose Windows Forms it has ("11.0"): an app for another runs on Windows alone.</summary>
    public static readonly string Dotnet = Said("FormsPackageDotnet");

    /// <summary>Whether it runs apps built for a target framework, a template's ("net11.0") or a project's ("net11.0-windows").</summary>
    public static bool Serves(string framework) => framework.Split('-')[0].Equals($"net{Dotnet}", StringComparison.OrdinalIgnoreCase);

    public static bool Is(string id) => id.Equals(Id, StringComparison.OrdinalIgnoreCase);

    private static string Said(string key) => typeof(FormsPackage).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(said => said.Key == key).Value!;
}
