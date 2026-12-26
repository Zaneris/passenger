using System.Diagnostics;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>A file's calls, by its path, which an app wrote for Windows: each is the call it is marked for, asked of where the path is here (<see cref="Here"/>).</summary>
[DebuggerNonUserCode]
public static class Files
{
    [InsteadOf(typeof(File), "AppendAllBytes")]
    public static void AppendAllBytes(string path, byte[] bytes) => File.AppendAllBytes(Here.Into(path), bytes);

    [InsteadOf(typeof(File), "AppendAllBytes")]
    public static void AppendAllBytes(string path, ReadOnlySpan<byte> bytes) => File.AppendAllBytes(Here.Into(path), bytes);

    [InsteadOf(typeof(File), "AppendAllBytesAsync")]
    public static Task AppendAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken) => File.AppendAllBytesAsync(Here.Into(path), bytes, cancellationToken);

    [InsteadOf(typeof(File), "AppendAllBytesAsync")]
    public static Task AppendAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => File.AppendAllBytesAsync(Here.Into(path), bytes, cancellationToken);

    [InsteadOf(typeof(File), "AppendAllLines")]
    public static void AppendAllLines(string path, IEnumerable<string> contents) => WholeLines.Write(path, FileMode.Append, contents, WholeLines.Letters);

    [InsteadOf(typeof(File), "AppendAllLines")]
    public static void AppendAllLines(string path, IEnumerable<string> contents, Encoding encoding) => WholeLines.Write(path, FileMode.Append, contents, encoding);

    [InsteadOf(typeof(File), "AppendAllLinesAsync")]
    public static Task AppendAllLinesAsync(string path, IEnumerable<string> contents, Encoding encoding, CancellationToken cancellationToken) => WholeLines.WriteAsync(path, FileMode.Append, contents, encoding, cancellationToken);

    [InsteadOf(typeof(File), "AppendAllLinesAsync")]
    public static Task AppendAllLinesAsync(string path, IEnumerable<string> contents, CancellationToken cancellationToken) => WholeLines.WriteAsync(path, FileMode.Append, contents, WholeLines.Letters, cancellationToken);

    [InsteadOf(typeof(File), "AppendAllText")]
    public static void AppendAllText(string path, ReadOnlySpan<char> contents) => File.AppendAllText(Here.Into(path), contents);

    [InsteadOf(typeof(File), "AppendAllText")]
    public static void AppendAllText(string path, ReadOnlySpan<char> contents, Encoding encoding) => File.AppendAllText(Here.Into(path), contents, encoding);

    [InsteadOf(typeof(File), "AppendAllText")]
    public static void AppendAllText(string path, string? contents) => File.AppendAllText(Here.Into(path), contents);

    [InsteadOf(typeof(File), "AppendAllText")]
    public static void AppendAllText(string path, string? contents, Encoding encoding) => File.AppendAllText(Here.Into(path), contents, encoding);

    [InsteadOf(typeof(File), "AppendAllTextAsync")]
    public static Task AppendAllTextAsync(string path, ReadOnlyMemory<char> contents, Encoding encoding, CancellationToken cancellationToken) => File.AppendAllTextAsync(Here.Into(path), contents, encoding, cancellationToken);

    [InsteadOf(typeof(File), "AppendAllTextAsync")]
    public static Task AppendAllTextAsync(string path, ReadOnlyMemory<char> contents, CancellationToken cancellationToken) => File.AppendAllTextAsync(Here.Into(path), contents, cancellationToken);

    [InsteadOf(typeof(File), "AppendAllTextAsync")]
    public static Task AppendAllTextAsync(string path, string? contents, Encoding encoding, CancellationToken cancellationToken) => File.AppendAllTextAsync(Here.Into(path), contents, encoding, cancellationToken);

    [InsteadOf(typeof(File), "AppendAllTextAsync")]
    public static Task AppendAllTextAsync(string path, string? contents, CancellationToken cancellationToken) => File.AppendAllTextAsync(Here.Into(path), contents, cancellationToken);

    [InsteadOf(typeof(File), "AppendText")]
    public static StreamWriter AppendText(string path) => LineEnds.Windows(File.AppendText(Here.Into(path)));

    [InsteadOf(typeof(File), "Copy")]
    public static void Copy(string sourceFileName, string destFileName) => File.Copy(Here.At(sourceFileName), Here.Into(destFileName));

    [InsteadOf(typeof(File), "Copy")]
    public static void Copy(string sourceFileName, string destFileName, bool overwrite) => File.Copy(Here.At(sourceFileName), Here.Into(destFileName), overwrite);

    [InsteadOf(typeof(File), "Create")]
    public static FileStream Create(string path) => File.Create(Here.Into(path));

    [InsteadOf(typeof(File), "Create")]
    public static FileStream Create(string path, int bufferSize) => File.Create(Here.Into(path), bufferSize);

    [InsteadOf(typeof(File), "Create")]
    public static FileStream Create(string path, int bufferSize, FileOptions options) => File.Create(Here.Into(path), bufferSize, options);

    [InsteadOf(typeof(File), "CreateSymbolicLink")]
    public static FileSystemInfo CreateSymbolicLink(string path, string pathToTarget) => File.CreateSymbolicLink(Here.At(path), Here.At(pathToTarget));

    [InsteadOf(typeof(File), "CreateText")]
    public static StreamWriter CreateText(string path) => LineEnds.Windows(File.CreateText(Here.Into(path)));

    [InsteadOf(typeof(File), "Delete")]
    public static void Delete(string path) => File.Delete(Here.At(path));

    [InsteadOf(typeof(File), "Exists")]
    public static bool Exists(string? path) => File.Exists(Here.At(path));

    [InsteadOf(typeof(File), "GetAttributes")]
    public static FileAttributes GetAttributes(string path) => File.GetAttributes(Here.At(path));

    [InsteadOf(typeof(File), "GetCreationTime")]
    public static DateTime GetCreationTime(string path) => File.GetCreationTime(Here.At(path));

    [InsteadOf(typeof(File), "GetCreationTimeUtc")]
    public static DateTime GetCreationTimeUtc(string path) => File.GetCreationTimeUtc(Here.At(path));

    [InsteadOf(typeof(File), "GetLastAccessTime")]
    public static DateTime GetLastAccessTime(string path) => File.GetLastAccessTime(Here.At(path));

    [InsteadOf(typeof(File), "GetLastAccessTimeUtc")]
    public static DateTime GetLastAccessTimeUtc(string path) => File.GetLastAccessTimeUtc(Here.At(path));

    [InsteadOf(typeof(File), "GetLastWriteTime")]
    public static DateTime GetLastWriteTime(string path) => File.GetLastWriteTime(Here.At(path));

    [InsteadOf(typeof(File), "GetLastWriteTimeUtc")]
    public static DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(Here.At(path));

    [InsteadOf(typeof(File), "Move")]
    public static void Move(string sourceFileName, string destFileName) => File.Move(Here.At(sourceFileName), Here.To(sourceFileName, destFileName));

    [InsteadOf(typeof(File), "Move")]
    public static void Move(string sourceFileName, string destFileName, bool overwrite) => File.Move(Here.At(sourceFileName), Here.To(sourceFileName, destFileName), overwrite);

    [InsteadOf(typeof(File), "Open")]
    public static FileStream Open(string path, FileMode mode) => File.Open(Here.Into(path, mode), mode);

    [InsteadOf(typeof(File), "Open")]
    public static FileStream Open(string path, FileMode mode, FileAccess access) => File.Open(Here.Into(path, mode), mode, access);

    [InsteadOf(typeof(File), "Open")]
    public static FileStream Open(string path, FileMode mode, FileAccess access, FileShare share) => File.Open(Here.Into(path, mode), mode, access, share);

    [InsteadOf(typeof(File), "Open")]
    public static FileStream Open(string path, FileStreamOptions options) => File.Open(Here.Into(path, options), options);

    [InsteadOf(typeof(File), "OpenHandle")]
    public static Microsoft.Win32.SafeHandles.SafeFileHandle OpenHandle(string path, FileMode mode, FileAccess access, FileShare share, FileOptions options, long preallocationSize) => File.OpenHandle(Here.Into(path, mode), mode, access, share, options, preallocationSize);

    [InsteadOf(typeof(File), "OpenRead")]
    public static FileStream OpenRead(string path) => File.OpenRead(Here.At(path));

    [InsteadOf(typeof(File), "OpenText")]
    public static StreamReader OpenText(string path) => File.OpenText(Here.At(path));

    [InsteadOf(typeof(File), "OpenWrite")]
    public static FileStream OpenWrite(string path) => File.OpenWrite(Here.Into(path));

    [InsteadOf(typeof(File), "ReadAllBytes")]
    public static byte[] ReadAllBytes(string path) => File.ReadAllBytes(Here.At(path));

    [InsteadOf(typeof(File), "ReadAllBytesAsync")]
    public static Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken) => File.ReadAllBytesAsync(Here.At(path), cancellationToken);

    [InsteadOf(typeof(File), "ReadAllLines")]
    public static string[] ReadAllLines(string path) => File.ReadAllLines(Here.At(path));

    [InsteadOf(typeof(File), "ReadAllLines")]
    public static string[] ReadAllLines(string path, Encoding encoding) => File.ReadAllLines(Here.At(path), encoding);

    [InsteadOf(typeof(File), "ReadAllLinesAsync")]
    public static Task<string[]> ReadAllLinesAsync(string path, Encoding encoding, CancellationToken cancellationToken) => File.ReadAllLinesAsync(Here.At(path), encoding, cancellationToken);

    [InsteadOf(typeof(File), "ReadAllLinesAsync")]
    public static Task<string[]> ReadAllLinesAsync(string path, CancellationToken cancellationToken) => File.ReadAllLinesAsync(Here.At(path), cancellationToken);

    [InsteadOf(typeof(File), "ReadAllText")]
    public static string ReadAllText(string path) => File.ReadAllText(Here.At(path));

    [InsteadOf(typeof(File), "ReadAllText")]
    public static string ReadAllText(string path, Encoding encoding) => File.ReadAllText(Here.At(path), encoding);

    [InsteadOf(typeof(File), "ReadAllTextAsync")]
    public static Task<string> ReadAllTextAsync(string path, Encoding encoding, CancellationToken cancellationToken) => File.ReadAllTextAsync(Here.At(path), encoding, cancellationToken);

    [InsteadOf(typeof(File), "ReadAllTextAsync")]
    public static Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) => File.ReadAllTextAsync(Here.At(path), cancellationToken);

    [InsteadOf(typeof(File), "ReadLines")]
    public static IEnumerable<string> ReadLines(string path) => File.ReadLines(Here.At(path));

    [InsteadOf(typeof(File), "ReadLines")]
    public static IEnumerable<string> ReadLines(string path, Encoding encoding) => File.ReadLines(Here.At(path), encoding);

    [InsteadOf(typeof(File), "ReadLinesAsync")]
    public static IAsyncEnumerable<string> ReadLinesAsync(string path, Encoding encoding, CancellationToken cancellationToken) => File.ReadLinesAsync(Here.At(path), encoding, cancellationToken);

    [InsteadOf(typeof(File), "ReadLinesAsync")]
    public static IAsyncEnumerable<string> ReadLinesAsync(string path, CancellationToken cancellationToken) => File.ReadLinesAsync(Here.At(path), cancellationToken);

    [InsteadOf(typeof(File), "Replace")]
    public static void Replace(string sourceFileName, string destinationFileName, string? destinationBackupFileName) => File.Replace(Here.At(sourceFileName), Here.At(destinationFileName), Here.At(destinationBackupFileName));

    [InsteadOf(typeof(File), "Replace")]
    public static void Replace(string sourceFileName, string destinationFileName, string? destinationBackupFileName, bool ignoreMetadataErrors) => File.Replace(Here.At(sourceFileName), Here.At(destinationFileName), Here.At(destinationBackupFileName), ignoreMetadataErrors);

    [InsteadOf(typeof(File), "ResolveLinkTarget")]
    public static FileSystemInfo? ResolveLinkTarget(string linkPath, bool returnFinalTarget) => File.ResolveLinkTarget(Here.At(linkPath), returnFinalTarget);

    [InsteadOf(typeof(File), "SetAttributes")]
    public static void SetAttributes(string path, FileAttributes fileAttributes) => File.SetAttributes(Here.At(path), fileAttributes);

    [InsteadOf(typeof(File), "SetCreationTime")]
    public static void SetCreationTime(string path, DateTime creationTime) => File.SetCreationTime(Here.At(path), creationTime);

    [InsteadOf(typeof(File), "SetCreationTimeUtc")]
    public static void SetCreationTimeUtc(string path, DateTime creationTimeUtc) => File.SetCreationTimeUtc(Here.At(path), creationTimeUtc);

    [InsteadOf(typeof(File), "SetLastAccessTime")]
    public static void SetLastAccessTime(string path, DateTime lastAccessTime) => File.SetLastAccessTime(Here.At(path), lastAccessTime);

    [InsteadOf(typeof(File), "SetLastAccessTimeUtc")]
    public static void SetLastAccessTimeUtc(string path, DateTime lastAccessTimeUtc) => File.SetLastAccessTimeUtc(Here.At(path), lastAccessTimeUtc);

    [InsteadOf(typeof(File), "SetLastWriteTime")]
    public static void SetLastWriteTime(string path, DateTime lastWriteTime) => File.SetLastWriteTime(Here.At(path), lastWriteTime);

    [InsteadOf(typeof(File), "SetLastWriteTimeUtc")]
    public static void SetLastWriteTimeUtc(string path, DateTime lastWriteTimeUtc) => File.SetLastWriteTimeUtc(Here.At(path), lastWriteTimeUtc);
}
