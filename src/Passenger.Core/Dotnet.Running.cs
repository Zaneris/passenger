using System.Runtime.InteropServices;

namespace Passenger.Core;

public static partial class Dotnet
{
    /// <summary>The installation a program built in a folder starts on, by its build's runtime configuration
    /// (<paramref name="runs"/>): the first that lacks none of the shared frameworks it names, and those looked in; null with
    /// none. The one the folder takes whatever its projects target comes first, so an app stays on the .NET the person named
    /// where another project's newer target has the folder build with another, then the one that builds, then every other.
    /// Off the window's thread.</summary>
    public static (DotnetFound? Found, IReadOnlyList<string> Looked) Running(string folder, RuntimeConfig runs, string? rollForward)
    {
        if (Find(folder) is not { } building)
        {
            return (null, []);
        }
        DotnetFound? first = HostSearch is null ? Choose(Every(), folder, DotnetInstallation.Read).Found : null;
        return Running([first ?? building, building, .. Every()], building.Host, runs, rollForward);
    }

    /// <summary><see cref="Running(string, RuntimeConfig, string?)"/> of these installations in their order, but those of
    /// another processor than the dotnet that builds (<paramref name="building"/>), which its apphost cannot load.</summary>
    internal static (DotnetFound? Found, IReadOnlyList<string> Looked) Running(IEnumerable<DotnetFound> candidates, string building, RuntimeConfig runs, string? rollForward)
    {
        IReadOnlyList<Architecture> processors = ProgramProcessors.Of(building);
        List<string> looked = [];
        foreach (DotnetFound each in candidates.DistinctBy(f => f.Root, PathNames.Comparer))
        {
            if (ProgramProcessors.Of(each.Host) is { Count: > 0 } own && processors.Count > 0 && !own.Intersect(processors).Any())
            {
                continue;
            }
            looked.Add(each.Root);
            if (DotnetInstallation.Lacking(runs, name => DotnetInstallation.Framework(each.Root, name), rollForward).Count == 0)
            {
                return (each, looked);
            }
        }
        return (null, looked);
    }

    /// <summary>Where dotnetup keeps .NET below the person's local data.</summary>
    public static string DotnetupBelow => Path.Combine("dotnetup", "dotnet");

    /// <summary>The folder dotnetup keeps .NET in, by its own documentation: <c>dotnet</c> in its data folder, which
    /// <see cref="RuntimeVariables.DotnetupData"/> names, else dotnetup's below the person's local data (Application Support on a Mac,
    /// XDG_DATA_HOME's elsewhere) under <paramref name="home"/>; null where none names a full path.</summary>
    public static string? DotnetupFolder(string home, Func<string, string?> variable)
    {
        if (variable(RuntimeVariables.DotnetupData) is { Length: > 0 } named && Path.IsPathRooted(named))
        {
            return Path.Combine(named, "dotnet");
        }
        string? local = OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "Application Support")
            : XdgFolders.Data(name => name == "HOME" ? home : variable(name));
        return local is { Length: > 0 } ? Path.Combine(local, DotnetupBelow) : null;
    }
}
