using System.Diagnostics;

namespace Passenger.WindowsForms;

/// <summary>A folder's calls, by its path, which an app wrote for Windows: each is the call it is marked for, asked of where the path is here (<see cref="Here"/>).</summary>
[DebuggerNonUserCode]
public static class Folders
{
    [InsteadOf(typeof(Directory), "CreateDirectory")]
    public static DirectoryInfo CreateDirectory(string path) => Directory.CreateDirectory(Here.At(path));

    [InsteadOf(typeof(Directory), "CreateSymbolicLink")]
    public static FileSystemInfo CreateSymbolicLink(string path, string pathToTarget) => Directory.CreateSymbolicLink(Here.At(path), Here.At(pathToTarget));

    [InsteadOf(typeof(Directory), "Delete")]
    public static void Delete(string path) => Directory.Delete(Here.At(path));

    [InsteadOf(typeof(Directory), "Delete")]
    public static void Delete(string path, bool recursive) => Directory.Delete(Here.At(path), recursive);

    [InsteadOf(typeof(Directory), "EnumerateDirectories")]
    public static IEnumerable<string> EnumerateDirectories(string path) => OperatingSystem.IsWindows() ? Directory.EnumerateDirectories(path) : Here.Search(path, folder => Directory.EnumerateDirectories(folder, "*", Here.Options()));

    [InsteadOf(typeof(Directory), "EnumerateDirectories")]
    public static IEnumerable<string> EnumerateDirectories(string path, string searchPattern) => OperatingSystem.IsWindows() ? Directory.EnumerateDirectories(path, searchPattern) : Here.Search(path, folder => Directory.EnumerateDirectories(folder, Here.Pattern(searchPattern), Here.Options()));

    [InsteadOf(typeof(Directory), "EnumerateDirectories")]
    public static IEnumerable<string> EnumerateDirectories(string path, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? Directory.EnumerateDirectories(path, searchPattern, enumerationOptions) : Here.Search(path, folder => Directory.EnumerateDirectories(folder, Here.Pattern(searchPattern), Here.Options(enumerationOptions)));

    [InsteadOf(typeof(Directory), "EnumerateDirectories")]
    public static IEnumerable<string> EnumerateDirectories(string path, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? Directory.EnumerateDirectories(path, searchPattern, searchOption) : Here.Search(path, folder => Directory.EnumerateDirectories(folder, Here.Pattern(searchPattern), Here.Options(searchOption)));

    [InsteadOf(typeof(Directory), "EnumerateFiles")]
    public static IEnumerable<string> EnumerateFiles(string path) => OperatingSystem.IsWindows() ? Directory.EnumerateFiles(path) : Here.Search(path, folder => Directory.EnumerateFiles(folder, "*", Here.Options()));

    [InsteadOf(typeof(Directory), "EnumerateFiles")]
    public static IEnumerable<string> EnumerateFiles(string path, string searchPattern) => OperatingSystem.IsWindows() ? Directory.EnumerateFiles(path, searchPattern) : Here.Search(path, folder => Directory.EnumerateFiles(folder, Here.Pattern(searchPattern), Here.Options()));

    [InsteadOf(typeof(Directory), "EnumerateFiles")]
    public static IEnumerable<string> EnumerateFiles(string path, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? Directory.EnumerateFiles(path, searchPattern, enumerationOptions) : Here.Search(path, folder => Directory.EnumerateFiles(folder, Here.Pattern(searchPattern), Here.Options(enumerationOptions)));

    [InsteadOf(typeof(Directory), "EnumerateFiles")]
    public static IEnumerable<string> EnumerateFiles(string path, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? Directory.EnumerateFiles(path, searchPattern, searchOption) : Here.Search(path, folder => Directory.EnumerateFiles(folder, Here.Pattern(searchPattern), Here.Options(searchOption)));

    [InsteadOf(typeof(Directory), "EnumerateFileSystemEntries")]
    public static IEnumerable<string> EnumerateFileSystemEntries(string path) => OperatingSystem.IsWindows() ? Directory.EnumerateFileSystemEntries(path) : Here.Search(path, folder => Directory.EnumerateFileSystemEntries(folder, "*", Here.Options()));

    [InsteadOf(typeof(Directory), "EnumerateFileSystemEntries")]
    public static IEnumerable<string> EnumerateFileSystemEntries(string path, string searchPattern) => OperatingSystem.IsWindows() ? Directory.EnumerateFileSystemEntries(path, searchPattern) : Here.Search(path, folder => Directory.EnumerateFileSystemEntries(folder, Here.Pattern(searchPattern), Here.Options()));

    [InsteadOf(typeof(Directory), "EnumerateFileSystemEntries")]
    public static IEnumerable<string> EnumerateFileSystemEntries(string path, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? Directory.EnumerateFileSystemEntries(path, searchPattern, enumerationOptions) : Here.Search(path, folder => Directory.EnumerateFileSystemEntries(folder, Here.Pattern(searchPattern), Here.Options(enumerationOptions)));

    [InsteadOf(typeof(Directory), "EnumerateFileSystemEntries")]
    public static IEnumerable<string> EnumerateFileSystemEntries(string path, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? Directory.EnumerateFileSystemEntries(path, searchPattern, searchOption) : Here.Search(path, folder => Directory.EnumerateFileSystemEntries(folder, Here.Pattern(searchPattern), Here.Options(searchOption)));

    [InsteadOf(typeof(Directory), "Exists")]
    public static bool Exists(string? path) => Here.At(path) is var there && (Directory.Exists(there) || Here.IsToBeMade(there));

    [InsteadOf(typeof(Directory), "GetCreationTime")]
    public static DateTime GetCreationTime(string path) => Directory.GetCreationTime(Here.At(path));

    [InsteadOf(typeof(Directory), "GetCreationTimeUtc")]
    public static DateTime GetCreationTimeUtc(string path) => Directory.GetCreationTimeUtc(Here.At(path));

    [InsteadOf(typeof(Directory), "GetDirectories")]
    public static string[] GetDirectories(string path) => OperatingSystem.IsWindows() ? Directory.GetDirectories(path) : Here.Search(path, folder => Directory.GetDirectories(folder, "*", Here.Options()));

    [InsteadOf(typeof(Directory), "GetDirectories")]
    public static string[] GetDirectories(string path, string searchPattern) => OperatingSystem.IsWindows() ? Directory.GetDirectories(path, searchPattern) : Here.Search(path, folder => Directory.GetDirectories(folder, Here.Pattern(searchPattern), Here.Options()));

    [InsteadOf(typeof(Directory), "GetDirectories")]
    public static string[] GetDirectories(string path, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? Directory.GetDirectories(path, searchPattern, enumerationOptions) : Here.Search(path, folder => Directory.GetDirectories(folder, Here.Pattern(searchPattern), Here.Options(enumerationOptions)));

    [InsteadOf(typeof(Directory), "GetDirectories")]
    public static string[] GetDirectories(string path, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? Directory.GetDirectories(path, searchPattern, searchOption) : Here.Search(path, folder => Directory.GetDirectories(folder, Here.Pattern(searchPattern), Here.Options(searchOption)));

    [InsteadOf(typeof(Directory), "GetDirectoryRoot")]
    public static string GetDirectoryRoot(string path) => Directory.GetDirectoryRoot(Here.At(path));

    [InsteadOf(typeof(Directory), "GetFiles")]
    public static string[] GetFiles(string path) => OperatingSystem.IsWindows() ? Directory.GetFiles(path) : Here.Search(path, folder => Directory.GetFiles(folder, "*", Here.Options()));

    [InsteadOf(typeof(Directory), "GetFiles")]
    public static string[] GetFiles(string path, string searchPattern) => OperatingSystem.IsWindows() ? Directory.GetFiles(path, searchPattern) : Here.Search(path, folder => Directory.GetFiles(folder, Here.Pattern(searchPattern), Here.Options()));

    [InsteadOf(typeof(Directory), "GetFiles")]
    public static string[] GetFiles(string path, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? Directory.GetFiles(path, searchPattern, enumerationOptions) : Here.Search(path, folder => Directory.GetFiles(folder, Here.Pattern(searchPattern), Here.Options(enumerationOptions)));

    [InsteadOf(typeof(Directory), "GetFiles")]
    public static string[] GetFiles(string path, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? Directory.GetFiles(path, searchPattern, searchOption) : Here.Search(path, folder => Directory.GetFiles(folder, Here.Pattern(searchPattern), Here.Options(searchOption)));

    [InsteadOf(typeof(Directory), "GetFileSystemEntries")]
    public static string[] GetFileSystemEntries(string path) => OperatingSystem.IsWindows() ? Directory.GetFileSystemEntries(path) : Here.Search(path, folder => Directory.GetFileSystemEntries(folder, "*", Here.Options()));

    [InsteadOf(typeof(Directory), "GetFileSystemEntries")]
    public static string[] GetFileSystemEntries(string path, string searchPattern) => OperatingSystem.IsWindows() ? Directory.GetFileSystemEntries(path, searchPattern) : Here.Search(path, folder => Directory.GetFileSystemEntries(folder, Here.Pattern(searchPattern), Here.Options()));

    [InsteadOf(typeof(Directory), "GetFileSystemEntries")]
    public static string[] GetFileSystemEntries(string path, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? Directory.GetFileSystemEntries(path, searchPattern, enumerationOptions) : Here.Search(path, folder => Directory.GetFileSystemEntries(folder, Here.Pattern(searchPattern), Here.Options(enumerationOptions)));

    [InsteadOf(typeof(Directory), "GetFileSystemEntries")]
    public static string[] GetFileSystemEntries(string path, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? Directory.GetFileSystemEntries(path, searchPattern, searchOption) : Here.Search(path, folder => Directory.GetFileSystemEntries(folder, Here.Pattern(searchPattern), Here.Options(searchOption)));

    [InsteadOf(typeof(Directory), "GetLastAccessTime")]
    public static DateTime GetLastAccessTime(string path) => Directory.GetLastAccessTime(Here.At(path));

    [InsteadOf(typeof(Directory), "GetLastAccessTimeUtc")]
    public static DateTime GetLastAccessTimeUtc(string path) => Directory.GetLastAccessTimeUtc(Here.At(path));

    [InsteadOf(typeof(Directory), "GetLastWriteTime")]
    public static DateTime GetLastWriteTime(string path) => Directory.GetLastWriteTime(Here.At(path));

    [InsteadOf(typeof(Directory), "GetLastWriteTimeUtc")]
    public static DateTime GetLastWriteTimeUtc(string path) => Directory.GetLastWriteTimeUtc(Here.At(path));

    [InsteadOf(typeof(Directory), "GetParent")]
    public static DirectoryInfo? GetParent(string path) => Directory.GetParent(Here.At(path));

    [InsteadOf(typeof(Directory), "Move")]
    public static void Move(string sourceDirName, string destDirName) => Directory.Move(Here.At(sourceDirName), Here.To(sourceDirName, destDirName));

    [InsteadOf(typeof(Directory), "ResolveLinkTarget")]
    public static FileSystemInfo? ResolveLinkTarget(string linkPath, bool returnFinalTarget) => Directory.ResolveLinkTarget(Here.At(linkPath), returnFinalTarget);

    [InsteadOf(typeof(Directory), "SetCreationTime")]
    public static void SetCreationTime(string path, DateTime creationTime) => Directory.SetCreationTime(Here.At(path), creationTime);

    [InsteadOf(typeof(Directory), "SetCreationTimeUtc")]
    public static void SetCreationTimeUtc(string path, DateTime creationTimeUtc) => Directory.SetCreationTimeUtc(Here.At(path), creationTimeUtc);

    [InsteadOf(typeof(Directory), "SetCurrentDirectory")]
    public static void SetCurrentDirectory(string path) => Directory.SetCurrentDirectory(Here.At(path));

    [InsteadOf(typeof(Directory), "SetLastAccessTime")]
    public static void SetLastAccessTime(string path, DateTime lastAccessTime) => Directory.SetLastAccessTime(Here.At(path), lastAccessTime);

    [InsteadOf(typeof(Directory), "SetLastAccessTimeUtc")]
    public static void SetLastAccessTimeUtc(string path, DateTime lastAccessTimeUtc) => Directory.SetLastAccessTimeUtc(Here.At(path), lastAccessTimeUtc);

    [InsteadOf(typeof(Directory), "SetLastWriteTime")]
    public static void SetLastWriteTime(string path, DateTime lastWriteTime) => Directory.SetLastWriteTime(Here.At(path), lastWriteTime);

    [InsteadOf(typeof(Directory), "SetLastWriteTimeUtc")]
    public static void SetLastWriteTimeUtc(string path, DateTime lastWriteTimeUtc) => Directory.SetLastWriteTimeUtc(Here.At(path), lastWriteTimeUtc);

    [InsteadOf(typeof(DirectoryInfo), ".ctor")]
    public static DirectoryInfo NewDirectoryInfo(string path) => new(Here.At(path));

    [InsteadOf(typeof(DirectoryInfo), "EnumerateDirectories")]
    public static IEnumerable<DirectoryInfo> EnumerateDirectories(DirectoryInfo on, string searchPattern) => OperatingSystem.IsWindows() ? on.EnumerateDirectories(searchPattern) : on.EnumerateDirectories(Here.Pattern(searchPattern), Here.Options());

    [InsteadOf(typeof(DirectoryInfo), "EnumerateDirectories")]
    public static IEnumerable<DirectoryInfo> EnumerateDirectories(DirectoryInfo on, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? on.EnumerateDirectories(searchPattern, enumerationOptions) : on.EnumerateDirectories(Here.Pattern(searchPattern), Here.Options(enumerationOptions));

    [InsteadOf(typeof(DirectoryInfo), "EnumerateDirectories")]
    public static IEnumerable<DirectoryInfo> EnumerateDirectories(DirectoryInfo on, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? on.EnumerateDirectories(searchPattern, searchOption) : on.EnumerateDirectories(Here.Pattern(searchPattern), Here.Options(searchOption));

    [InsteadOf(typeof(DirectoryInfo), "EnumerateFiles")]
    public static IEnumerable<FileInfo> EnumerateFiles(DirectoryInfo on, string searchPattern) => OperatingSystem.IsWindows() ? on.EnumerateFiles(searchPattern) : on.EnumerateFiles(Here.Pattern(searchPattern), Here.Options());

    [InsteadOf(typeof(DirectoryInfo), "EnumerateFiles")]
    public static IEnumerable<FileInfo> EnumerateFiles(DirectoryInfo on, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? on.EnumerateFiles(searchPattern, enumerationOptions) : on.EnumerateFiles(Here.Pattern(searchPattern), Here.Options(enumerationOptions));

    [InsteadOf(typeof(DirectoryInfo), "EnumerateFiles")]
    public static IEnumerable<FileInfo> EnumerateFiles(DirectoryInfo on, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? on.EnumerateFiles(searchPattern, searchOption) : on.EnumerateFiles(Here.Pattern(searchPattern), Here.Options(searchOption));

    [InsteadOf(typeof(DirectoryInfo), "EnumerateFileSystemInfos")]
    public static IEnumerable<FileSystemInfo> EnumerateFileSystemInfos(DirectoryInfo on, string searchPattern) => OperatingSystem.IsWindows() ? on.EnumerateFileSystemInfos(searchPattern) : on.EnumerateFileSystemInfos(Here.Pattern(searchPattern), Here.Options());

    [InsteadOf(typeof(DirectoryInfo), "EnumerateFileSystemInfos")]
    public static IEnumerable<FileSystemInfo> EnumerateFileSystemInfos(DirectoryInfo on, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? on.EnumerateFileSystemInfos(searchPattern, enumerationOptions) : on.EnumerateFileSystemInfos(Here.Pattern(searchPattern), Here.Options(enumerationOptions));

    [InsteadOf(typeof(DirectoryInfo), "EnumerateFileSystemInfos")]
    public static IEnumerable<FileSystemInfo> EnumerateFileSystemInfos(DirectoryInfo on, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? on.EnumerateFileSystemInfos(searchPattern, searchOption) : on.EnumerateFileSystemInfos(Here.Pattern(searchPattern), Here.Options(searchOption));

    [InsteadOf(typeof(DirectoryInfo), "GetDirectories")]
    public static DirectoryInfo[] GetDirectories(DirectoryInfo on, string searchPattern) => OperatingSystem.IsWindows() ? on.GetDirectories(searchPattern) : on.GetDirectories(Here.Pattern(searchPattern), Here.Options());

    [InsteadOf(typeof(DirectoryInfo), "GetDirectories")]
    public static DirectoryInfo[] GetDirectories(DirectoryInfo on, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? on.GetDirectories(searchPattern, enumerationOptions) : on.GetDirectories(Here.Pattern(searchPattern), Here.Options(enumerationOptions));

    [InsteadOf(typeof(DirectoryInfo), "GetDirectories")]
    public static DirectoryInfo[] GetDirectories(DirectoryInfo on, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? on.GetDirectories(searchPattern, searchOption) : on.GetDirectories(Here.Pattern(searchPattern), Here.Options(searchOption));

    [InsteadOf(typeof(DirectoryInfo), "GetFiles")]
    public static FileInfo[] GetFiles(DirectoryInfo on, string searchPattern) => OperatingSystem.IsWindows() ? on.GetFiles(searchPattern) : on.GetFiles(Here.Pattern(searchPattern), Here.Options());

    [InsteadOf(typeof(DirectoryInfo), "GetFiles")]
    public static FileInfo[] GetFiles(DirectoryInfo on, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? on.GetFiles(searchPattern, enumerationOptions) : on.GetFiles(Here.Pattern(searchPattern), Here.Options(enumerationOptions));

    [InsteadOf(typeof(DirectoryInfo), "GetFiles")]
    public static FileInfo[] GetFiles(DirectoryInfo on, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? on.GetFiles(searchPattern, searchOption) : on.GetFiles(Here.Pattern(searchPattern), Here.Options(searchOption));

    [InsteadOf(typeof(DirectoryInfo), "GetFileSystemInfos")]
    public static FileSystemInfo[] GetFileSystemInfos(DirectoryInfo on, string searchPattern) => OperatingSystem.IsWindows() ? on.GetFileSystemInfos(searchPattern) : on.GetFileSystemInfos(Here.Pattern(searchPattern), Here.Options());

    [InsteadOf(typeof(DirectoryInfo), "GetFileSystemInfos")]
    public static FileSystemInfo[] GetFileSystemInfos(DirectoryInfo on, string searchPattern, EnumerationOptions enumerationOptions) => OperatingSystem.IsWindows() ? on.GetFileSystemInfos(searchPattern, enumerationOptions) : on.GetFileSystemInfos(Here.Pattern(searchPattern), Here.Options(enumerationOptions));

    [InsteadOf(typeof(DirectoryInfo), "GetFileSystemInfos")]
    public static FileSystemInfo[] GetFileSystemInfos(DirectoryInfo on, string searchPattern, SearchOption searchOption) => OperatingSystem.IsWindows() ? on.GetFileSystemInfos(searchPattern, searchOption) : on.GetFileSystemInfos(Here.Pattern(searchPattern), Here.Options(searchOption));

    [InsteadOf(typeof(DirectoryInfo), "MoveTo")]
    public static void MoveTo(DirectoryInfo on, string destDirName) => on.MoveTo(Here.To(on.FullName, destDirName));
}
