using System.Collections.Concurrent;

namespace Passenger.Core;

/// <summary>Whether a .cshtml is a view of .NET Framework's Razor (ASP.NET MVC 5, Web Pages) or of ASP.NET Core's, as its folder tells: the
/// configuration of .NET Framework's Razor stands in a Web.config over every such view, which ASP.NET Core has none of. A
/// folder's answer is kept until a Web.config changes (<see cref="Forget"/>).</summary>
public static class FrameworkViews
{
    /// <summary>The configuration's section, whose presence tells.</summary>
    public const string Section = "system.web.webPages.razor";

    private const string Configuration = "Web.config";

    /// <summary>What ASP.NET Core's views import, which .NET Framework's never have: an app moved to ASP.NET Core may still have the old
    /// Web.config beside it.</summary>
    private const string CoreImports = "_ViewImports.cshtml";

    /// <summary>How many folders up a configuration is looked for: areas' views lie a few below theirs.</summary>
    private const int Reach = 8;

    private static readonly ConcurrentDictionary<string, bool> Told = new(PathNames.Comparer);

    /// <summary>Whether a view's path is under such a configuration; false for one of no whole path, which is no file's.</summary>
    public static bool Holds(string path) =>
        path.EndsWith(RazorFiles.Page, StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(path) && Path.GetDirectoryName(path) is { } folder && Told.GetOrAdd(folder, Look);

    /// <summary>Whether a file is one that tells.</summary>
    public static bool IsToldBy(string path) => Path.GetFileName(path) is var name && (name.Equals(Configuration, StringComparison.OrdinalIgnoreCase) || name.Equals(CoreImports, StringComparison.OrdinalIgnoreCase));

    /// <summary>Has every folder looked at again: one that tells came, went or changed (<see cref="IsToldBy"/>).</summary>
    public static void Forget() => Told.Clear();

    private static bool Look(string folder)
    {
        string? at = folder;
        for (int up = 0; at is not null && up < Reach; up++, at = Path.GetDirectoryName(at))
        {
            try
            {
                if (FoundPaths.Askable(at) && File.Exists(Path.Combine(at, CoreImports)))
                {
                    return false;
                }
                if (FoundPaths.Askable(at) && Directory.EnumerateFiles(at, "*.config").FirstOrDefault(f => Path.GetFileName(f).Equals(Configuration, StringComparison.OrdinalIgnoreCase)) is { } config
                    && File.ReadAllText(config).Contains(Section, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // One that can't be read says nothing.
            }
        }
        return false;
    }
}
