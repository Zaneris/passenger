using System.Diagnostics;

namespace Passenger.WindowsForms;

/// <summary>Path's members for an app written for Windows, whose paths may have a backslash and a drive in them: read as Windows reads
/// them (<see cref="WindowsPath"/>) where they do, and by .NET where they are this system's own.</summary>
[DebuggerNonUserCode]
public static class Paths
{
    /// <summary>Whether a text is .NET's to read: on Windows any, elsewhere one that reads alike on both.</summary>
    private static bool IsOwn(ReadOnlySpan<char> path) => OperatingSystem.IsWindows() || !WindowsPath.IsWritten(path);

    [InsteadOf(typeof(Path), nameof(Path.ChangeExtension))]
    public static string? ChangeExtension(string? path, string? extension) => IsOwn(path) ? Path.ChangeExtension(path, extension) : WindowsPath.ChangeExtension(path, extension);

    [InsteadOf(typeof(Path), nameof(Path.Combine))]
    public static string Combine(string path1, string path2) => Joined([path1, path2], Path.Combine, takesRoots: true);

    [InsteadOf(typeof(Path), nameof(Path.Combine))]
    public static string Combine(string path1, string path2, string path3) => Joined([path1, path2, path3], Path.Combine, takesRoots: true);

    [InsteadOf(typeof(Path), nameof(Path.Combine))]
    public static string Combine(string path1, string path2, string path3, string path4) => Joined([path1, path2, path3, path4], Path.Combine, takesRoots: true);

    [InsteadOf(typeof(Path), nameof(Path.Combine))]
    public static string Combine(string[] paths) => Joined(paths, Path.Combine, takesRoots: true);

    [InsteadOf(typeof(Path), nameof(Path.Combine))]
    public static string Combine(ReadOnlySpan<string> paths) => Joined(paths.ToArray(), Path.Combine, takesRoots: true);

    [InsteadOf(typeof(Path), nameof(Path.Join))]
    public static string Join(string? path1, string? path2) => Joined([path1, path2], Path.Join, takesRoots: false);

    [InsteadOf(typeof(Path), nameof(Path.Join))]
    public static string Join(string? path1, string? path2, string? path3) => Joined([path1, path2, path3], Path.Join, takesRoots: false);

    [InsteadOf(typeof(Path), nameof(Path.Join))]
    public static string Join(string? path1, string? path2, string? path3, string? path4) => Joined([path1, path2, path3, path4], Path.Join, takesRoots: false);

    [InsteadOf(typeof(Path), nameof(Path.Join))]
    public static string Join(string?[] paths) => Joined(paths, Path.Join, takesRoots: false);

    [InsteadOf(typeof(Path), nameof(Path.Join))]
    public static string Join(ReadOnlySpan<string?> paths) => Joined(paths.ToArray(), Path.Join, takesRoots: false);

    /// <summary>Parts together, by .NET where none is written for Windows or one is missing, which it refuses.</summary>
    private static string Joined<T>(T[] parts, Func<T[], string> own, bool takesRoots) where T : class? =>
        parts is null || Array.Exists(parts, each => takesRoots && each is null) || !Array.Exists(parts, each => !IsOwn(each as string)) ? own(parts!) : WindowsPath.Joined(parts.Cast<string?>(), takesRoots);

    [InsteadOf(typeof(Path), nameof(Path.EndsInDirectorySeparator))]
    public static bool EndsInDirectorySeparator(string? path) => IsOwn(path) ? Path.EndsInDirectorySeparator(path) : WindowsPath.IsSeparator(path![^1]);

    [InsteadOf(typeof(Path), nameof(Path.Exists))]
    public static bool Exists(string? path) => Path.Exists(Here.At(path));

    [InsteadOf(typeof(Path), nameof(Path.GetDirectoryName))]
    public static string? GetDirectoryName(string? path) => IsOwn(path) ? Path.GetDirectoryName(path) : WindowsPath.GetDirectoryName(path);

    [InsteadOf(typeof(Path), nameof(Path.GetDirectoryName))]
    public static ReadOnlySpan<char> GetDirectoryName(ReadOnlySpan<char> path) => IsOwn(path) ? Path.GetDirectoryName(path) : WindowsPath.GetDirectoryName(path.ToString());

    [InsteadOf(typeof(Path), nameof(Path.GetExtension))]
    public static string? GetExtension(string? path) => IsOwn(path) ? Path.GetExtension(path) : WindowsPath.GetExtension(path).ToString();

    [InsteadOf(typeof(Path), nameof(Path.GetExtension))]
    public static ReadOnlySpan<char> GetExtension(ReadOnlySpan<char> path) => IsOwn(path) ? Path.GetExtension(path) : WindowsPath.GetExtension(path);

    [InsteadOf(typeof(Path), nameof(Path.GetFileName))]
    public static string? GetFileName(string? path) => IsOwn(path) ? Path.GetFileName(path) : WindowsPath.GetFileName(path).ToString();

    [InsteadOf(typeof(Path), nameof(Path.GetFileName))]
    public static ReadOnlySpan<char> GetFileName(ReadOnlySpan<char> path) => IsOwn(path) ? Path.GetFileName(path) : WindowsPath.GetFileName(path);

    [InsteadOf(typeof(Path), nameof(Path.GetFileNameWithoutExtension))]
    public static string? GetFileNameWithoutExtension(string? path) => IsOwn(path) ? Path.GetFileNameWithoutExtension(path) : WindowsPath.GetFileNameWithoutExtension(path).ToString();

    [InsteadOf(typeof(Path), nameof(Path.GetFileNameWithoutExtension))]
    public static ReadOnlySpan<char> GetFileNameWithoutExtension(ReadOnlySpan<char> path) => IsOwn(path) ? Path.GetFileNameWithoutExtension(path) : WindowsPath.GetFileNameWithoutExtension(path);

    /// <summary>One from a drive's root is whole as it is written; any other is this system's, below the folder worked in.</summary>
    [InsteadOf(typeof(Path), nameof(Path.GetFullPath))]
    public static string GetFullPath(string path) => IsOwn(path) ? Here.Shown(Path.GetFullPath(path)) : IsFromDrive(path) ? WindowsPath.FromRoot(path) : Here.Shown(Path.GetFullPath(Here.Places.Written(path)));

    [InsteadOf(typeof(Path), nameof(Path.GetFullPath))]
    public static string GetFullPath(string path, string basePath) =>
        IsOwn(path) && IsOwn(basePath) ? Here.Shown(Path.GetFullPath(path, basePath))
        : WindowsPath.RootOf(basePath) >= 3 && path.Trim(' ').Length == 0 ? basePath
        : WindowsPath.RootOf(basePath) == 3 && WindowsPath.RootOf(path) <= 3 ? WindowsPath.FromRoot(WindowsPath.From(path, basePath))
        : !IsOwn(basePath) && WindowsPath.RootOf(basePath) < 3 && basePath[0] != '/' ? throw new ArgumentException("The folder a path is made whole by must be whole itself.", nameof(basePath))
        : IsFromDrive(path) ? WindowsPath.FromRoot(path)
        : Here.Shown(Path.GetFullPath(Here.Places.Written(path), Here.Places.Written(basePath)));

    private static bool IsFromDrive(string path) => WindowsPath.RootOf(path) == 3 || path.StartsWith(WindowsPath.Separator) && !path.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>What no file's name holds on Windows: an app takes these out of a name it makes, and a backslash left in one would part it.</summary>
    [InsteadOf(typeof(Path), nameof(Path.GetInvalidFileNameChars))]
    public static char[] GetInvalidFileNameChars() => OperatingSystem.IsWindows() ? Path.GetInvalidFileNameChars() : [.. WindowsPath.InvalidInNames];

    [InsteadOf(typeof(Path), nameof(Path.GetInvalidPathChars))]
    public static char[] GetInvalidPathChars() => OperatingSystem.IsWindows() ? Path.GetInvalidPathChars() : [.. WindowsPath.InvalidInPaths];

    [InsteadOf(typeof(Path), nameof(Path.GetPathRoot))]
    public static string? GetPathRoot(string? path) => IsOwn(path) ? Path.GetPathRoot(path) : WindowsPath.GetPathRoot(path);

    [InsteadOf(typeof(Path), nameof(Path.GetPathRoot))]
    public static ReadOnlySpan<char> GetPathRoot(ReadOnlySpan<char> path) => IsOwn(path) ? Path.GetPathRoot(path) : path[..WindowsPath.RootOf(path)];

    /// <summary>Between two written for Windows the one Windows gives; where one of them is this system's, both are read as that first, so the person's folder is one by either name.</summary>
    [InsteadOf(typeof(Path), nameof(Path.GetRelativePath))]
    public static string GetRelativePath(string relativeTo, string path)
    {
        if (IsOwn(relativeTo) && IsOwn(path))
        {
            return Path.GetRelativePath(relativeTo, path);
        }
        (string folder, string whole) = (Whole(relativeTo), Whole(path));
        if (folder.StartsWith('/') || whole.StartsWith('/'))
        {
            (folder, whole) = (Here.Shown(Here.Places.Written(folder)), Here.Shown(Here.Places.Written(whole)));
        }
        return folder.StartsWith('/') && whole.StartsWith('/') ? Path.GetRelativePath(folder, whole).Replace('/', WindowsPath.Separator) : WindowsPath.Relative(folder, whole);

        static string Whole(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) ? path : GetFullPath(path);
    }

    [InsteadOf(typeof(Path), nameof(Path.HasExtension))]
    public static bool HasExtension(string? path) => IsOwn(path) ? Path.HasExtension(path) : WindowsPath.GetExtension(path).Length > 0;

    [InsteadOf(typeof(Path), nameof(Path.IsPathFullyQualified))]
    public static bool IsPathFullyQualified(string path) => IsOwn(path) ? Path.IsPathFullyQualified(path) : path[0] == '/' || WindowsPath.RootOf(path) > 2;

    [InsteadOf(typeof(Path), nameof(Path.IsPathRooted))]
    public static bool IsPathRooted(string? path) => IsOwn(path) ? Path.IsPathRooted(path) : WindowsPath.IsPathRooted(path);

    [InsteadOf(typeof(Path), nameof(Path.TrimEndingDirectorySeparator))]
    public static string TrimEndingDirectorySeparator(string path) =>
        IsOwn(path) ? Path.TrimEndingDirectorySeparator(path) : WindowsPath.IsSeparator(path[^1]) && path.Length > WindowsPath.RootOf(path) ? path[..^1] : path;

    [InsteadOf(typeof(Environment), "set_CurrentDirectory")]
    public static void SetCurrentDirectory(string value) => Environment.CurrentDirectory = Here.At(value);

    [InsteadOf(typeof(Environment), "get_CurrentDirectory")]
    [InsteadOf(typeof(Directory), nameof(Directory.GetCurrentDirectory))]
    public static string GetCurrentDirectory() => Here.Shown(Environment.CurrentDirectory);

    [InsteadOf(typeof(FileSystemInfo), "get_FullName", IsVirtual = true)]
    public static string FullName(FileSystemInfo on) => Here.Shown(on.FullName);

    [InsteadOf(typeof(FileInfo), "get_DirectoryName")]
    public static string? DirectoryName(FileInfo on) => Here.Shown(on.DirectoryName);

    [InsteadOf(typeof(FileStream), "get_Name", IsVirtual = true)]
    public static string Name(FileStream on) => Here.Shown(on.Name);

    [InsteadOf(typeof(FileSystemWatcher), "get_Path")]
    public static string Watched(FileSystemWatcher on) => Here.Shown(on.Path);

    [InsteadOf(typeof(FileSystemEventArgs), "get_FullPath")]
    public static string FullPath(FileSystemEventArgs on) => Here.Shown(on.FullPath);

    [InsteadOf(typeof(RenamedEventArgs), "get_OldFullPath")]
    public static string OldFullPath(RenamedEventArgs on) => Here.Shown(on.OldFullPath);

    /// <summary>A folder below one the app has: its name may be parted by a backslash, and have another letter case.</summary>
    [InsteadOf(typeof(DirectoryInfo), nameof(DirectoryInfo.CreateSubdirectory))]
    public static DirectoryInfo CreateSubdirectory(DirectoryInfo on, string path) => OperatingSystem.IsWindows() || string.IsNullOrEmpty(path) ? on.CreateSubdirectory(path)
        : on.CreateSubdirectory(Path.GetRelativePath(on.FullName, Here.At(Path.Join(on.FullName, Here.Pattern(path)))));
}
