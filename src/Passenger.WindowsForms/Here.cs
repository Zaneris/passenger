using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Passenger.WindowsForms;

/// <summary>Where the paths of the app running are on this system (<see cref="PathPlaces"/>): its drives in a folder of its own among
/// the person's app data, by its name. On Windows each is itself.</summary>
[DebuggerNonUserCode]
public static class Here
{
    /// <summary>The app's own folder among the person's app data.</summary>
    private static readonly string Own = Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), Assembly.GetEntryAssembly()?.GetName().Name ?? AppDomain.CurrentDomain.FriendlyName);

    private static readonly Lazy<PathPlaces> Found = new(() => new PathPlaces
    {
        Drives = Own,
        DrivesFollowed = Followed(Own),
        Home = Folder(Environment.SpecialFolder.UserProfile),
        Roaming = Folder(Environment.SpecialFolder.ApplicationData),
        Local = Folder(Environment.SpecialFolder.LocalApplicationData),
        Temporary = Path.GetTempPath(),
        Exists = Path.Exists,
        Alike = new FolderNames().Alike,
    });

    /// <summary>Whether <c>C:</c> was seen to be there.</summary>
    private static bool hasDrive;

    /// <summary>The app's places, for a file dialog to name its drives.</summary>
    public static PathPlaces Places => Found.Value;

    private static string Folder(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

    /// <summary>The folder with each link in its path followed, as far as it is there.</summary>
    private static string Followed(string folder)
    {
        string at = "/";
        foreach (string part in folder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            at = Path.Combine(at, part);
            if (Directory.Exists(at) && Directory.ResolveLinkTarget(at, returnFinalTarget: true) is { } target)
            {
                at = Followed(target.FullName);
            }
        }
        return at;
    }

    /// <summary>What to ask .NET by in place of the path an app gives; null as given, for .NET to refuse as it does.</summary>
    public static string At(string? path)
    {
        if (OperatingSystem.IsWindows() || string.IsNullOrEmpty(path) || path.Contains('\0', StringComparison.Ordinal))
        {
            return path!;
        }
        PathPlaces places = Places;
        string here = places.Of(path);
        // As on Windows, C: is there from the start, and what else has a letter only where something was made on it.
        if (!hasDrive && IsBelow(here, places.DriveOf('C')))
        {
            hasDrive = Directory.CreateDirectory(places.DriveOf('C')).Exists;
        }
        return here;
    }

    private static bool IsBelow(string path, string folder) => path.StartsWith(folder, StringComparison.Ordinal) && (path.Length == folder.Length || path[folder.Length] == '/');

    /// <summary>Where <paramref name="from"/> goes, both as the app gives them: where what is found there is that itself, in another
    /// letter case, it takes the name as it is written now.</summary>
    public static string To(string from, string? to)
    {
        string there = At(to);
        if (OperatingSystem.IsWindows() || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(there))
        {
            return there;
        }
        string goal = Path.TrimEndingDirectorySeparator(there), source = Path.TrimEndingDirectorySeparator(At(from));
        string name = WindowsPath.GetFileName(to.AsSpan().TrimEnd(['/', WindowsPath.Separator])).ToString();
        return name.Length > 0 && Path.GetFullPath(goal) == Path.GetFullPath(source) && name.Equals(Path.GetFileName(goal), StringComparison.OrdinalIgnoreCase) ? Path.Join(Path.GetDirectoryName(goal), name) : there;
    }

    /// <summary>A path .NET answers with, as the app shows it (<see cref="PathPlaces.Shown"/>).</summary>
    [return: NotNullIfNotNull(nameof(here))]
    public static string? Shown(string? here) => OperatingSystem.IsWindows() || here is null ? here : Places.Shown(here);

    /// <summary>A path where .NET takes an address of the web's too, which is left as it is.</summary>
    public static string AtUri(string? path) => path?.Contains("://", StringComparison.Ordinal) == true || path?.StartsWith("file:", StringComparison.OrdinalIgnoreCase) == true ? path : At(path);

    /// <summary>What a search is asked for: a folder may be parted from it by a backslash.</summary>
    public static string Pattern(string? pattern) => OperatingSystem.IsWindows() ? pattern! : pattern?.Replace(WindowsPath.Separator, '/')!;

    /// <summary>How a search the app says nothing more of goes, as Windows': by names in any letter case, hidden files among them.</summary>
    public static EnumerationOptions Options(SearchOption option = SearchOption.TopDirectoryOnly) => new()
    {
        MatchCasing = MatchCasing.CaseInsensitive,
        MatchType = MatchType.Win32,
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        RecurseSubdirectories = option == SearchOption.AllDirectories,
    };

    /// <summary>The options an app gives, letter case taken as Windows takes it where they leave that to the system.</summary>
    public static EnumerationOptions Options(EnumerationOptions options) => options is null or { MatchCasing: not MatchCasing.PlatformDefault } ? options! : new()
    {
        MatchCasing = MatchCasing.CaseInsensitive,
        MatchType = options.MatchType,
        AttributesToSkip = options.AttributesToSkip,
        IgnoreInaccessible = options.IgnoreInaccessible,
        RecurseSubdirectories = options.RecurseSubdirectories,
        MaxRecursionDepth = options.MaxRecursionDepth,
        ReturnSpecialDirectories = options.ReturnSpecialDirectories,
        BufferSize = options.BufferSize,
    };

    /// <summary>A search's answers, each written from the folder as the app gave it.</summary>
    public static string[] Search(string path, Func<string, string[]> search)
    {
        string folder = At(path);
        return Array.ConvertAll(search(folder), each => PathPlaces.Back(path, folder, each));
    }

    /// <summary><see cref="Search(string, Func{string, string[]})"/> of answers read as they come.</summary>
    public static IEnumerable<string> Search(string path, Func<string, IEnumerable<string>> search)
    {
        string folder = At(path);
        return search(folder).Select(each => PathPlaces.Back(path, folder, each));
    }
}
