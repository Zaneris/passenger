using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>The projects of a .NET Framework solution that are deployed as something only Visual Studio's own build steps make: an Office
/// add-in (VSTO), an extension for Visual Studio (VSIX) and a SharePoint project, whose code is built and has its help as any
/// library's, files of Passenger's standing in the place of the steps they import, and a setup project (.vdproj), which is no
/// MSBuild project, so is never read or built.</summary>
public static class VisualStudioProjects
{
    private const string SetupExtension = ".vdproj";

    /// <summary>What MSBuild names a solution's project that it can't build by, after the project's own path.</summary>
    private const string PassedOver = ".metaproj";

    /// <summary>SharePoint's, of 2010 and since, each beside the kind of Workflow 3 in every project its templates make.</summary>
    private static readonly string[] SharePoints = ["{BB1F664B-9266-4FD6-B973-E1E44974B511}", "{C1CDDADD-2546-481F-9697-4EA41081F2FC}"];

    public static bool IsSetup(string path) => PathNames.HasExtension(path, [SetupExtension]);

    /// <summary>The setup project a build says it passes over; null for any other path.</summary>
    public static string? SetupPassedOver(string path) => path.EndsWith(SetupExtension + PassedOver, StringComparison.OrdinalIgnoreCase) ? path[..^PassedOver.Length] : null;

    /// <summary>Whether the kinds a project's ProjectTypeGuids names are a SharePoint project's.</summary>
    internal static bool IsSharePoint(string kinds) => SharePoints.Any(kind => kinds.Contains(kind, StringComparison.OrdinalIgnoreCase));

    /// <summary>What is said of such a project; null for any other.</summary>
    internal static Words? Unmade(ProjectModel project) => IsSetup(project.Path) ? ProjectWords.SetupUnbuilt(project.Name)
        : project.Property(MSBuildNames.ProjectTypeGuids) is not { } kinds ? null
        : kinds.Contains("{BAA0C2D2-18E2-41B9-852F-F413020CAA33}", StringComparison.OrdinalIgnoreCase) ? ProjectWords.OfficeAddInUnmade(project.Name)
        : kinds.Contains("{82B43B9B-A64C-4715-B499-D71E9CA2BD60}", StringComparison.OrdinalIgnoreCase) ? ProjectWords.ExtensionUnmade(project.Name)
        : IsSharePoint(kinds) ? ProjectWords.SharePointUnmade(project.Name) : null;
}
