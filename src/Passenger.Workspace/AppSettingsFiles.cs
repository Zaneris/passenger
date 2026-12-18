using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>An app's settings files as .NET's host reads them from its folder: appsettings.json for every environment, then
/// appsettings.{environment}.json for the one it runs in, whose keys take the place of the first's; and any other JSON file
/// its code adds to its configuration by name (<see cref="Loaded"/>), which .NET's configuration reads the same way.</summary>
public static class AppSettingsFiles
{
    /// <summary>The settings of every environment.</summary>
    public const string Base = "appsettings.json";

    /// <summary>An environment's settings: appsettings.Development.json.</summary>
    public static string Of(string environment) => $"appsettings.{environment}.json";

    /// <summary>The files an app running in any of some environments reads, as its configuration reads them: the base first,
    /// then each environment's.</summary>
    public static IReadOnlyList<string> Read(IEnumerable<string> environments) => [Base, .. environments.Select(Of)];

    /// <summary>Whether a file is one, by its name, letter case aside: appsettings.json or appsettings.{anything}.json.</summary>
    public static bool Is(string path) => Path.GetFileName(path) is var name
        && (name.Equals(Base, StringComparison.OrdinalIgnoreCase) || EnvironmentOf(name) is not null);

    /// <summary>Whether a file is an app's settings file by its name (<see cref="Is(string)"/>), or one of <paramref name="loaded"/>,
    /// the files the apps' code adds to its configuration (<see cref="Loaded"/>'s).</summary>
    public static bool Is(string path, IReadOnlyList<string> loaded) => Is(path) || loaded.Any(file => Names(file, path));

    /// <summary>The file a project's code adds to its configuration by the path it writes (AddJsonFile's, <c>*</c> for each part
    /// the code fills in), under the project's folder, which a run reads it from; null where a part filled in is a folder's.</summary>
    public static string? Loaded(string project, string written)
    {
        string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, written));
        return Path.GetDirectoryName(path) is { } folder && !folder.Contains('*', StringComparison.Ordinal) ? path : null;
    }

    /// <summary>The files a loaded file names (<see cref="Loaded"/>): itself where the code fills in no part of its name, else
    /// each file of its folder its name matches (<see cref="Names"/>), which reads the disk.</summary>
    public static IReadOnlyList<string> Matching(string loaded)
    {
        if (!Path.GetFileName(loaded).Contains('*', StringComparison.Ordinal))
        {
            return [loaded];
        }
        string folder = Path.GetDirectoryName(loaded)!;
        try
        {
            return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder).Where(file => Names(loaded, file))] : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Whether a loaded file (<see cref="Loaded"/>) is the file at <paramref name="path"/>: in the same folder, by a name
    /// each <c>*</c> of which stands for any run of characters, in the letter case the folder tells apart.</summary>
    public static bool Names(string loaded, string path)
    {
        if (Path.GetDirectoryName(loaded) is not { } folder || Path.GetDirectoryName(path) is not { } within || !PathNames.Same(folder, within))
        {
            return false;
        }
        StringComparison names = PathNames.CaseIgnoredIn(folder) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string[] parts = Path.GetFileName(loaded).Split('*');
        ReadOnlySpan<char> name = Path.GetFileName(path.AsSpan());
        if (parts.Length == 1)
        {
            return name.Equals(parts[0], names);
        }
        if (name.Length < parts[0].Length + parts[^1].Length || !name.StartsWith(parts[0], names) || !name.EndsWith(parts[^1], names))
        {
            return false;
        }
        ReadOnlySpan<char> between = name[parts[0].Length..^parts[^1].Length];
        foreach (string part in parts[1..^1])
        {
            int at = between.IndexOf(part, names);
            if (at < 0)
            {
                return false;
            }
            between = between[(at + part.Length)..];
        }
        return true;
    }

    /// <summary>The environment a settings file is of, by its name (Development for appsettings.Development.json); null for
    /// the base or any other file.</summary>
    public static string? EnvironmentOf(string path)
    {
        string name = Path.GetFileName(path);
        const string Start = "appsettings.", End = ".json";
        return name.Length > Start.Length + End.Length && name.StartsWith(Start, StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(End, StringComparison.OrdinalIgnoreCase)
            ? name[Start.Length..^End.Length] : null;
    }
}
