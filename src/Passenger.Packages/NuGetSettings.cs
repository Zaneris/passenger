using System.Xml;
using NuGet.Common;
using NuGet.Configuration;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>NuGet's settings for a folder, read past a nuget.config too deep for them: NuGet's reader recurses as deep as a
/// file's elements go, and a thread's stack that runs out ends the process. A config above where the person's folders end
/// (<see cref="FoldersUp"/>) is left out.</summary>
public static class NuGetSettings
{
    /// <summary>How deep a config's elements may go, past what any is written to and short of what NuGet's reader reaches.</summary>
    private const int DeepestNesting = 64;

    private static readonly string[] Names = ["nuget.config", "NuGet.config", "NuGet.Config"];

    /// <summary>The settings of a folder and those above it of the person's (<see cref="FoldersUp"/>), the user's and the
    /// machine's: a config in a folder above where the walk ends, or one another user put in the person's, is left out
    /// unread, so nothing in it, nor its not reading, reaches them. A config nested too deeply is a
    /// <see cref="NuGetConfigurationException"/>, as one that does not read is.</summary>
    public static ISettings Load(string root)
    {
        HashSet<string> persons = new(FoldersUp.From(root), PathNames.Comparer);
        RefuseTooDeep(Files(root).Where(f => !LeftOut(root, f, persons)));
        if (!Walked(root).Any(f => LeftOut(root, f, persons)))
        {
            return Settings.LoadDefaultSettings(root);
        }
        // NuGet's order: the walk's configs nearest first, then the user's and the machine's, which its load with no folder reads.
        return Settings.LoadSettingsGivenConfigPaths([.. Walked(root).Where(f => !LeftOut(root, f, persons)), .. Settings.LoadDefaultSettings(null).GetConfigFilePaths()]);
    }

    /// <summary>Refuses the first of the configs nested too deeply to read, as a <see cref="NuGetConfigurationException"/>,
    /// before any reader that recurses through one is given it.</summary>
    [VerbatimWords("a nuget.config refused as NuGet refuses one, in English as NuGet's own configuration errors beside it")]
    internal static void RefuseTooDeep(IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            if (TooDeep(file))
            {
                throw new NuGetConfigurationException($"{file} is nested too deeply to read");
            }
        }
    }

    /// <summary>Whether a folder is the root or one above it, where NuGet's walk up looks for configs.</summary>
    private static bool Over(string root, string folder) => PathNames.Same(root, folder) || PathNames.IsUnder(root, folder);

    /// <summary>Whether a config NuGet's walk up would read is left out: past where the person's folders end
    /// (<paramref name="persons"/>), or not the person's own; never the user's or the machine's.</summary>
    private static bool LeftOut(string root, string file, IReadOnlySet<string> persons) =>
        Path.GetDirectoryName(file) is { } folder && Over(root, folder)
        && !(persons.Contains(folder) && FoldersUp.Found(folder, Path.GetFileName(file)) is not null);

    /// <summary>The config NuGet's walk up reads in the folder and each above it, nearest first: the first of its names
    /// there, in its order.</summary>
    private static IEnumerable<string> Walked(string root)
    {
        for (DirectoryInfo? folder = new(root); folder is not null; folder = folder.Parent)
        {
            if (Settings.OrderedSettingsFileNames.Select(name => Path.Combine(folder.FullName, name)).FirstOrDefault(File.Exists) is { } config)
            {
                yield return config;
            }
        }
    }

    /// <summary>The package cache a folder's restores use (NUGET_PACKAGES, else the globalPackagesFolder its configs name,
    /// else the user's); null where its configs do not read, so the cache is unknown.</summary>
    public static string? GlobalPackagesFolder(string folder)
    {
        try
        {
            return SettingsUtility.GetGlobalPackagesFolder(Load(folder));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NuGetConfigurationException)
        {
            return null;
        }
    }

    /// <summary>The package cache to look in for a folder's packages: the one its restores use (<see cref="GlobalPackagesFolder"/>),
    /// else, where its configs do not read, the one NuGet takes where none names one: NUGET_PACKAGES, else the user's
    /// .nuget/packages.</summary>
    public static string PackageCache(string folder) =>
        PackageCache(folder, Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary><see cref="PackageCache(string)"/>, the environment read through <paramref name="variable"/> and the user's
    /// own folder <paramref name="home"/>.</summary>
    public static string PackageCache(string folder, Func<string, string?> variable, string home) =>
        GlobalPackagesFolder(folder) ?? (variable("NUGET_PACKAGES") is { Length: > 0 } set ? set : Path.Combine(home, ".nuget", "packages"));

    /// <summary>Every folder a restore of a folder's leaves its packages in, as NuGet looks in them: its cache (<see cref="PackageCache(string)"/>),
    /// then the fallback folders its configs or NUGET_FALLBACK_PACKAGES name, whose packages are copied nowhere.</summary>
    public static IReadOnlyList<string> PackageFolders(string folder)
    {
        string cache = PackageCache(folder);
        try
        {
            return [cache, .. SettingsUtility.GetFallbackPackageFolders(Load(folder))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NuGetConfigurationException)
        {
            return [cache];
        }
    }

    /// <summary>The package cache the person's own configuration names, whatever a folder's configs say: NUGET_PACKAGES,
    /// else the globalPackagesFolder of the user's and the machine's configs, else the user's .nuget/packages; null where
    /// those configs do not read.</summary>
    public static string? PersonsPackageCache()
    {
        try
        {
            return Persons().Any(TooDeep) ? null : SettingsUtility.GetGlobalPackagesFolder(Settings.LoadDefaultSettings(null));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NuGetConfigurationException)
        {
            return null;
        }
    }

    /// <summary>The configs NuGet reads for a folder, by the places it looks in.</summary>
    private static IEnumerable<string> Files(string root)
    {
        for (DirectoryInfo? folder = new(root); folder is not null; folder = folder.Parent)
        {
            foreach (string name in Names)
            {
                yield return Path.Combine(folder.FullName, name);
            }
        }
        foreach (string file in Persons())
        {
            yield return file;
        }
    }

    /// <summary>The user's own configs, which NuGet reads whatever the folder.</summary>
    private static IEnumerable<string> Persons()
    {
        string user = NuGetEnvironment.GetFolderPath(NuGetFolderPath.UserSettingsDirectory);
        yield return Path.Combine(user, Settings.DefaultSettingsFileName);
        string extra = Path.Combine(user, "config");
        if (Directory.Exists(extra))
        {
            foreach (string file in Directory.EnumerateFiles(extra, "*.config"))
            {
                yield return file;
            }
        }
    }

    /// <summary>Whether a file's elements go past the deepest; none that is not there or does not read, which NuGet says.</summary>
    private static bool TooDeep(string file)
    {
        if (!File.Exists(file))
        {
            return false;
        }
        try
        {
            using XmlReader reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            while (reader.Read())
            {
                if (reader.Depth > DeepestNesting)
                {
                    return true;
                }
            }
        }
        catch (Exception unread) when (unread is XmlException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        return false;
    }
}
