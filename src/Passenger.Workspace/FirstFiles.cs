using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>The one file a person sees first in a folder that opens with no file of its own to come back to: the main file
/// of the projects just made there (<see cref="MainIn"/>), else the folder's README (<see cref="ReadmeIn"/>).</summary>
public static class FirstFiles
{
    private static readonly EnumerationOptions AnyCase = new() { MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = 0 };

    /// <summary>The README at a folder's top by its canonical path, <c>README.md</c> before any other casing of it, and those
    /// before a <c>README</c> with no extension; null where there is none, the folder cannot be listed, or a link leads the
    /// file out of the folder. Lists the folder, so never on the window's thread.</summary>
    public static string? ReadmeIn(string folder)
    {
        try
        {
            string? best = Directory.EnumerateFiles(folder, "readme*", AnyCase).Where(f => IsReadme(Path.GetFileName(f)))
                .OrderBy(f => ReadmeRank(Path.GetFileName(f))).ThenBy(f => f, StringComparer.Ordinal).FirstOrDefault();
            return best is not null && PathNames.Canonical(best) is { } real && PathNames.IsUnder(real, PathNames.Canonical(folder)) && File.Exists(real) ? real : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether a file's name is one a folder's README has.</summary>
    public static bool IsReadme(string name) => ReadmeRank(name) < int.MaxValue;

    private static int ReadmeRank(string name) => name switch
    {
        "README.md" => 0,
        _ when name.Equals("README.md", StringComparison.OrdinalIgnoreCase) => 1,
        "README" => 2,
        _ when name.Equals("README", StringComparison.OrdinalIgnoreCase) => 3,
        _ => int.MaxValue,
    };

    /// <summary>The main file of projects just made, by their folders (<see cref="MainOf"/>); null where they hold none, or a
    /// folder cannot be read.</summary>
    public static string? MainIn(IReadOnlyList<string> folders)
    {
        try
        {
            Dictionary<string, string> files = new(StringComparer.Ordinal);
            foreach (string folder in folders.Select(PathNames.Canonical).Distinct(PathNames.Comparer))
            {
                foreach (string file in PathNames.FilesUnder(folder, sub => !IgnoredFolders.Is(sub) && !Passed.Contains(Path.GetFileName(sub))).SelectMany(f => f.Files))
                {
                    if (PathNames.Relative(file, folder) is { } relative)
                    {
                        files.TryAdd(relative, file);
                    }
                }
            }
            return MainOf(files.Keys) is { } main ? files[main] : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The folders of a project's own whose files are nobody's to begin with: served as they are, one system's part of
    /// an app for several, or the project's launch profiles.</summary>
    private static readonly HashSet<string> Passed = new(StringComparer.OrdinalIgnoreCase) { "wwwroot", "Platforms", "Properties" };

    /// <summary>The main files by name, the first there the one: what starts an app of several, the page or window a person
    /// sees of one, then the program itself.</summary>
    private static readonly string[] Named =
    [
        "AppHost.cs",
        "Home.razor", "Index.razor", "Index.cshtml",
        "MainPage.xaml", "MainWindow.xaml", "MainWindow.axaml", "MainView.axaml", "Form1.cs", "Form1.vb",
        "Main.cs", "main.gd", "MainActivity.cs",
        "Program.cs", "Program.fs", "Program.vb",
    ];

    /// <summary>Code files a project's templates put beside its main one, which say how it is compiled or run.</summary>
    private static readonly string[] Beside = ["Usings.cs", "Settings.cs", "AssemblyInfo.cs", "AssemblyInfo.fs", "Imports.razor", "Interop.cs"];

    /// <summary>The main file among a project's files, given by their paths below its folder with '/': one named as a main file
    /// is, else the first code file at its top (a library's class, a test's first file); null where there is neither.</summary>
    public static string? MainOf(IEnumerable<string> files)
    {
        List<string> nearest = [.. files.OrderBy(f => f.Count(c => c == '/')).ThenBy(f => f, StringComparer.Ordinal)];
        foreach (string name in Named)
        {
            if (nearest.FirstOrDefault(f => f.AsSpan(f.LastIndexOf('/') + 1).Equals(name, StringComparison.OrdinalIgnoreCase)) is { } main)
            {
                return main;
            }
        }
        return nearest.FirstOrDefault(f => !f.Contains('/') && PathNames.HasExtension(f, [".cs", ".fs", ".vb", RazorFiles.Component])
            && !Beside.Any(b => f.EndsWith(b, StringComparison.OrdinalIgnoreCase)));
    }
}
