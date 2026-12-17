using System.Text.Json;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>The packages a project's last restore brought, as NuGet lists them beside the project's assets file to tell
/// whether a restore has anything to do (project.nuget.cache). One gone from the package folders since (a cache cleaned, a
/// folder another machine or a container restored) leaves the assets still naming it, so nothing that reads those alone
/// restores the project, and the SDK says it only of a package whose assemblies it resolves. The app compiles this file
/// too, so both ends look one way.</summary>
public static class RestoredPackages
{
    private const string List = "project.nuget.cache";

    /// <summary>The first package of the restore that wrote the assets file at <paramref name="assets"/> that is not there any
    /// more, by its id and version as its folder names them, <paramref name="there"/> asked of each package's own file; null
    /// where each is there, where that restore failed, or where it left no list.</summary>
    public static (string Id, string Version)? Gone(string assets, Func<string, bool> there)
    {
        string list = Path.Join(Path.GetDirectoryName(assets), List);
        if (!File.Exists(list))
        {
            return null;
        }
        IReadOnlyList<string> packages;
        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(list));
            packages = JsonMembers.Bool(read.RootElement, "success") == true ? JsonMembers.Texts(read.RootElement, "expectedPackageFiles") : [];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
        // <folder>/<id>/<version>/<id>.<version>.nupkg.sha512, as the system that restored writes its paths.
        return packages.FirstOrDefault(p => !there(p))?.Split('/', '\\') is [.., { } id, { } version, _] ? (id, version) : null;
    }
}
