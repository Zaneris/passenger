using System.Diagnostics;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>The writes of a whole file an app wrote for Windows makes, each the call it is marked for and no other, as Passenger's own code
/// writes none so (src/BannedFileWrites.txt): asked of where the path is here (<see cref="Here"/>).</summary>
[DebuggerNonUserCode]
public static class FileWrites
{
    [InsteadOf(typeof(File), "WriteAllBytes")]
    public static void WriteAllBytes(string path, byte[] bytes) => File.WriteAllBytes(Here.Into(path), bytes);

    [InsteadOf(typeof(File), "WriteAllBytes")]
    public static void WriteAllBytes(string path, ReadOnlySpan<byte> bytes) => File.WriteAllBytes(Here.Into(path), bytes);

    [InsteadOf(typeof(File), "WriteAllBytesAsync")]
    public static Task WriteAllBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken) => File.WriteAllBytesAsync(Here.Into(path), bytes, cancellationToken);

    [InsteadOf(typeof(File), "WriteAllBytesAsync")]
    public static Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => File.WriteAllBytesAsync(Here.Into(path), bytes, cancellationToken);

    [InsteadOf(typeof(File), "WriteAllLines")]
    public static void WriteAllLines(string path, IEnumerable<string> contents) => WholeLines.Write(path, FileMode.Create, contents, WholeLines.Letters);

    [InsteadOf(typeof(File), "WriteAllLines")]
    public static void WriteAllLines(string path, IEnumerable<string> contents, Encoding encoding) => WholeLines.Write(path, FileMode.Create, contents, encoding);

    [InsteadOf(typeof(File), "WriteAllLines")]
    public static void WriteAllLines(string path, string[] contents) => WholeLines.Write(path, FileMode.Create, contents, WholeLines.Letters);

    [InsteadOf(typeof(File), "WriteAllLines")]
    public static void WriteAllLines(string path, string[] contents, Encoding encoding) => WholeLines.Write(path, FileMode.Create, contents, encoding);

    [InsteadOf(typeof(File), "WriteAllLinesAsync")]
    public static Task WriteAllLinesAsync(string path, IEnumerable<string> contents, Encoding encoding, CancellationToken cancellationToken) => WholeLines.WriteAsync(path, FileMode.Create, contents, encoding, cancellationToken);

    [InsteadOf(typeof(File), "WriteAllLinesAsync")]
    public static Task WriteAllLinesAsync(string path, IEnumerable<string> contents, CancellationToken cancellationToken) => WholeLines.WriteAsync(path, FileMode.Create, contents, WholeLines.Letters, cancellationToken);

    [InsteadOf(typeof(File), "WriteAllText")]
    public static void WriteAllText(string path, ReadOnlySpan<char> contents) => File.WriteAllText(Here.Into(path), contents);

    [InsteadOf(typeof(File), "WriteAllText")]
    public static void WriteAllText(string path, ReadOnlySpan<char> contents, Encoding encoding) => File.WriteAllText(Here.Into(path), contents, encoding);

    [InsteadOf(typeof(File), "WriteAllText")]
    public static void WriteAllText(string path, string? contents) => File.WriteAllText(Here.Into(path), contents);

    [InsteadOf(typeof(File), "WriteAllText")]
    public static void WriteAllText(string path, string? contents, Encoding encoding) => File.WriteAllText(Here.Into(path), contents, encoding);

    [InsteadOf(typeof(File), "WriteAllTextAsync")]
    public static Task WriteAllTextAsync(string path, ReadOnlyMemory<char> contents, Encoding encoding, CancellationToken cancellationToken) => File.WriteAllTextAsync(Here.Into(path), contents, encoding, cancellationToken);

    [InsteadOf(typeof(File), "WriteAllTextAsync")]
    public static Task WriteAllTextAsync(string path, ReadOnlyMemory<char> contents, CancellationToken cancellationToken) => File.WriteAllTextAsync(Here.Into(path), contents, cancellationToken);

    [InsteadOf(typeof(File), "WriteAllTextAsync")]
    public static Task WriteAllTextAsync(string path, string? contents, Encoding encoding, CancellationToken cancellationToken) => File.WriteAllTextAsync(Here.Into(path), contents, encoding, cancellationToken);

    [InsteadOf(typeof(File), "WriteAllTextAsync")]
    public static Task WriteAllTextAsync(string path, string? contents, CancellationToken cancellationToken) => File.WriteAllTextAsync(Here.Into(path), contents, cancellationToken);
}
