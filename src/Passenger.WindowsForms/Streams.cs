using System.Diagnostics;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>What is opened by a file's path, which an app wrote for Windows: each is the call it is marked for, asked of where the path is here (<see cref="Here"/>).</summary>
[DebuggerNonUserCode]
public static class Streams
{
    [InsteadOf(typeof(FileInfo), ".ctor")]
    public static FileInfo NewFileInfo(string fileName) => new(Here.At(fileName));

    [InsteadOf(typeof(FileInfo), "CopyTo")]
    public static FileInfo CopyTo(FileInfo on, string destFileName) => on.CopyTo(Here.Into(destFileName));

    [InsteadOf(typeof(FileInfo), "CopyTo")]
    public static FileInfo CopyTo(FileInfo on, string destFileName, bool overwrite) => on.CopyTo(Here.Into(destFileName), overwrite);

    [InsteadOf(typeof(FileInfo), "AppendText")]
    public static StreamWriter AppendText(FileInfo on) => LineEnds.Windows(on.AppendText());

    [InsteadOf(typeof(FileInfo), "CreateText")]
    public static StreamWriter CreateText(FileInfo on) => LineEnds.Windows(on.CreateText());

    [InsteadOf(typeof(FileInfo), "MoveTo")]
    public static void MoveTo(FileInfo on, string destFileName) => on.MoveTo(Here.To(on.FullName, destFileName));

    [InsteadOf(typeof(FileInfo), "MoveTo")]
    public static void MoveTo(FileInfo on, string destFileName, bool overwrite) => on.MoveTo(Here.To(on.FullName, destFileName), overwrite);

    [InsteadOf(typeof(FileInfo), "Replace")]
    public static FileInfo Replace(FileInfo on, string destinationFileName, string? destinationBackupFileName) => on.Replace(Here.At(destinationFileName), Here.At(destinationBackupFileName));

    [InsteadOf(typeof(FileInfo), "Replace")]
    public static FileInfo Replace(FileInfo on, string destinationFileName, string? destinationBackupFileName, bool ignoreMetadataErrors) => on.Replace(Here.At(destinationFileName), Here.At(destinationBackupFileName), ignoreMetadataErrors);

    [InsteadOf(typeof(FileStream), ".ctor")]
    public static FileStream NewFileStream(string path, FileMode mode) => new(Here.Into(path, mode), mode);

    [InsteadOf(typeof(FileStream), ".ctor")]
    public static FileStream NewFileStream(string path, FileMode mode, FileAccess access) => new(Here.Into(path, mode), mode, access);

    [InsteadOf(typeof(FileStream), ".ctor")]
    public static FileStream NewFileStream(string path, FileMode mode, FileAccess access, FileShare share) => new(Here.Into(path, mode), mode, access, share);

    [InsteadOf(typeof(FileStream), ".ctor")]
    public static FileStream NewFileStream(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize) => new(Here.Into(path, mode), mode, access, share, bufferSize);

    [InsteadOf(typeof(FileStream), ".ctor")]
    public static FileStream NewFileStream(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, bool useAsync) => new(Here.Into(path, mode), mode, access, share, bufferSize, useAsync);

    [InsteadOf(typeof(FileStream), ".ctor")]
    public static FileStream NewFileStream(string path, FileMode mode, FileAccess access, FileShare share, int bufferSize, FileOptions options) => new(Here.Into(path, mode), mode, access, share, bufferSize, options);

    [InsteadOf(typeof(FileStream), ".ctor")]
    public static FileStream NewFileStream(string path, FileStreamOptions options) => new(Here.Into(path, options), options);

    [InsteadOf(typeof(StreamReader), ".ctor")]
    public static StreamReader NewStreamReader(string path) => new(Here.At(path));

    [InsteadOf(typeof(StreamReader), ".ctor")]
    public static StreamReader NewStreamReader(string path, bool detectEncodingFromByteOrderMarks) => new(Here.At(path), detectEncodingFromByteOrderMarks);

    [InsteadOf(typeof(StreamReader), ".ctor")]
    public static StreamReader NewStreamReader(string path, FileStreamOptions options) => new(Here.At(path), options);

    [InsteadOf(typeof(StreamReader), ".ctor")]
    public static StreamReader NewStreamReader(string path, Encoding? encoding) => new(Here.At(path), encoding);

    [InsteadOf(typeof(StreamReader), ".ctor")]
    public static StreamReader NewStreamReader(string path, Encoding? encoding, bool detectEncodingFromByteOrderMarks) => new(Here.At(path), encoding, detectEncodingFromByteOrderMarks);

    [InsteadOf(typeof(StreamReader), ".ctor")]
    public static StreamReader NewStreamReader(string path, Encoding? encoding, bool detectEncodingFromByteOrderMarks, int bufferSize) => new(Here.At(path), encoding, detectEncodingFromByteOrderMarks, bufferSize);

    [InsteadOf(typeof(StreamReader), ".ctor")]
    public static StreamReader NewStreamReader(string path, Encoding? encoding, bool detectEncodingFromByteOrderMarks, FileStreamOptions options) => new(Here.At(path), encoding, detectEncodingFromByteOrderMarks, options);

    [InsteadOf(typeof(TextWriterTraceListener), ".ctor")]
    public static TextWriterTraceListener NewTextWriterTraceListener(string? fileName) => new TraceFile(Here.Into(fileName), null);

    [InsteadOf(typeof(TextWriterTraceListener), ".ctor")]
    public static TextWriterTraceListener NewTextWriterTraceListener(string? fileName, string? name) => new TraceFile(Here.Into(fileName), name);

    [InsteadOf(typeof(TextWriterTraceListener), ".ctor")]
    public static TextWriterTraceListener NewTextWriterTraceListener(Stream stream) => new(LineEnds.To(stream, null, -1, leaveOpen: false));

    [InsteadOf(typeof(TextWriterTraceListener), ".ctor")]
    public static TextWriterTraceListener NewTextWriterTraceListener(Stream stream, string? name) => new(LineEnds.To(stream, null, -1, leaveOpen: false), name);

    /// <summary>.NET opens the file at the first line written, so its lines' end is given then.</summary>
    private sealed class TraceFile(string? file, string? name) : TextWriterTraceListener(file, name)
    {
        public override void WriteLine(string? message)
        {
            if (Writer is { } to)
            {
                to.NewLine = LineEnds.New;
            }
            base.WriteLine(message);
        }
    }

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(Stream stream) => LineEnds.To(stream, null, -1, false);

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(Stream stream, Encoding? encoding) => LineEnds.To(stream, encoding, -1, false);

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(Stream stream, Encoding? encoding, int bufferSize) => LineEnds.To(stream, encoding, bufferSize, false);

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(Stream stream, Encoding? encoding, int bufferSize, bool leaveOpen) => LineEnds.To(stream, encoding, bufferSize, leaveOpen);

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(string path) => new(Here.Into(path)) { NewLine = LineEnds.New };

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(string path, bool append) => new(Here.Into(path), append) { NewLine = LineEnds.New };

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(string path, bool append, Encoding? encoding) => new(Here.Into(path), append, encoding) { NewLine = LineEnds.New };

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(string path, bool append, Encoding? encoding, int bufferSize) => new(Here.Into(path), append, encoding, bufferSize) { NewLine = LineEnds.New };

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(string path, FileStreamOptions options) => new(Here.Into(path, options), options) { NewLine = LineEnds.New };

    [InsteadOf(typeof(StreamWriter), ".ctor")]
    public static StreamWriter NewStreamWriter(string path, Encoding? encoding, FileStreamOptions options) => new(Here.Into(path, options), encoding, options) { NewLine = LineEnds.New };

    [InsteadOf(typeof(FileSystemWatcher), ".ctor")]
    public static FileSystemWatcher NewFileSystemWatcher(string path) => new(Here.At(path));

    [InsteadOf(typeof(FileSystemWatcher), ".ctor")]
    public static FileSystemWatcher NewFileSystemWatcher(string path, string filter) => new(Here.At(path), filter);

    [InsteadOf(typeof(FileSystemWatcher), "set_Path")]
    public static void SetPath(FileSystemWatcher on, string value) => on.Path = Here.At(value);

    [InsteadOf(typeof(MemoryMappedFile), "CreateFromFile")]
    public static MemoryMappedFile CreateFromFile(string path) => MemoryMappedFile.CreateFromFile(Here.At(path));

    [InsteadOf(typeof(MemoryMappedFile), "CreateFromFile")]
    public static MemoryMappedFile CreateFromFile(string path, FileMode mode) => MemoryMappedFile.CreateFromFile(Here.Into(path, mode), mode);

    [InsteadOf(typeof(MemoryMappedFile), "CreateFromFile")]
    public static MemoryMappedFile CreateFromFile(string path, FileMode mode, string? mapName) => MemoryMappedFile.CreateFromFile(Here.Into(path, mode), mode, mapName);

    [InsteadOf(typeof(MemoryMappedFile), "CreateFromFile")]
    public static MemoryMappedFile CreateFromFile(string path, FileMode mode, string? mapName, long capacity) => MemoryMappedFile.CreateFromFile(Here.Into(path, mode), mode, mapName, capacity);

    [InsteadOf(typeof(MemoryMappedFile), "CreateFromFile")]
    public static MemoryMappedFile CreateFromFile(string path, FileMode mode, string? mapName, long capacity, MemoryMappedFileAccess access) => MemoryMappedFile.CreateFromFile(Here.Into(path, mode), mode, mapName, capacity, access);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectory")]
    public static void CreateFromDirectory(string sourceDirectoryName, Stream destination) => ZipFile.CreateFromDirectory(Here.At(sourceDirectoryName), destination);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectory")]
    public static void CreateFromDirectory(string sourceDirectoryName, Stream destination, CompressionLevel compressionLevel, bool includeBaseDirectory) => ZipFile.CreateFromDirectory(Here.At(sourceDirectoryName), destination, compressionLevel, includeBaseDirectory);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectory")]
    public static void CreateFromDirectory(string sourceDirectoryName, Stream destination, CompressionLevel compressionLevel, bool includeBaseDirectory, Encoding? entryNameEncoding) => ZipFile.CreateFromDirectory(Here.At(sourceDirectoryName), destination, compressionLevel, includeBaseDirectory, entryNameEncoding);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectory")]
    public static void CreateFromDirectory(string sourceDirectoryName, string destinationArchiveFileName) => ZipFile.CreateFromDirectory(Here.At(sourceDirectoryName), Here.Into(destinationArchiveFileName));

    [InsteadOf(typeof(ZipFile), "CreateFromDirectory")]
    public static void CreateFromDirectory(string sourceDirectoryName, string destinationArchiveFileName, CompressionLevel compressionLevel, bool includeBaseDirectory) => ZipFile.CreateFromDirectory(Here.At(sourceDirectoryName), Here.Into(destinationArchiveFileName), compressionLevel, includeBaseDirectory);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectory")]
    public static void CreateFromDirectory(string sourceDirectoryName, string destinationArchiveFileName, CompressionLevel compressionLevel, bool includeBaseDirectory, Encoding? entryNameEncoding) => ZipFile.CreateFromDirectory(Here.At(sourceDirectoryName), Here.Into(destinationArchiveFileName), compressionLevel, includeBaseDirectory, entryNameEncoding);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectoryAsync")]
    public static Task CreateFromDirectoryAsync(string sourceDirectoryName, Stream destination, CompressionLevel compressionLevel, bool includeBaseDirectory, Encoding? entryNameEncoding, CancellationToken cancellationToken) => ZipFile.CreateFromDirectoryAsync(Here.At(sourceDirectoryName), destination, compressionLevel, includeBaseDirectory, entryNameEncoding, cancellationToken);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectoryAsync")]
    public static Task CreateFromDirectoryAsync(string sourceDirectoryName, Stream destination, CompressionLevel compressionLevel, bool includeBaseDirectory, CancellationToken cancellationToken) => ZipFile.CreateFromDirectoryAsync(Here.At(sourceDirectoryName), destination, compressionLevel, includeBaseDirectory, cancellationToken);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectoryAsync")]
    public static Task CreateFromDirectoryAsync(string sourceDirectoryName, Stream destination, CancellationToken cancellationToken) => ZipFile.CreateFromDirectoryAsync(Here.At(sourceDirectoryName), destination, cancellationToken);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectoryAsync")]
    public static Task CreateFromDirectoryAsync(string sourceDirectoryName, string destinationArchiveFileName, CompressionLevel compressionLevel, bool includeBaseDirectory, Encoding? entryNameEncoding, CancellationToken cancellationToken) => ZipFile.CreateFromDirectoryAsync(Here.At(sourceDirectoryName), Here.Into(destinationArchiveFileName), compressionLevel, includeBaseDirectory, entryNameEncoding, cancellationToken);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectoryAsync")]
    public static Task CreateFromDirectoryAsync(string sourceDirectoryName, string destinationArchiveFileName, CompressionLevel compressionLevel, bool includeBaseDirectory, CancellationToken cancellationToken) => ZipFile.CreateFromDirectoryAsync(Here.At(sourceDirectoryName), Here.Into(destinationArchiveFileName), compressionLevel, includeBaseDirectory, cancellationToken);

    [InsteadOf(typeof(ZipFile), "CreateFromDirectoryAsync")]
    public static Task CreateFromDirectoryAsync(string sourceDirectoryName, string destinationArchiveFileName, CancellationToken cancellationToken) => ZipFile.CreateFromDirectoryAsync(Here.At(sourceDirectoryName), Here.Into(destinationArchiveFileName), cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(Stream source, string destinationDirectoryName) => ZipFile.ExtractToDirectory(source, Here.At(destinationDirectoryName));

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(Stream source, string destinationDirectoryName, bool overwriteFiles) => ZipFile.ExtractToDirectory(source, Here.At(destinationDirectoryName), overwriteFiles);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(Stream source, string destinationDirectoryName, Encoding? entryNameEncoding) => ZipFile.ExtractToDirectory(source, Here.At(destinationDirectoryName), entryNameEncoding);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(Stream source, string destinationDirectoryName, Encoding? entryNameEncoding, bool overwriteFiles) => ZipFile.ExtractToDirectory(source, Here.At(destinationDirectoryName), entryNameEncoding, overwriteFiles);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(string sourceArchiveFileName, string destinationDirectoryName) => ZipFile.ExtractToDirectory(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName));

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(string sourceArchiveFileName, string destinationDirectoryName, bool overwriteFiles) => ZipFile.ExtractToDirectory(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName), overwriteFiles);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(string sourceArchiveFileName, string destinationDirectoryName, Encoding? entryNameEncoding) => ZipFile.ExtractToDirectory(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName), entryNameEncoding);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectory")]
    public static void ExtractToDirectory(string sourceArchiveFileName, string destinationDirectoryName, Encoding? entryNameEncoding, bool overwriteFiles) => ZipFile.ExtractToDirectory(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName), entryNameEncoding, overwriteFiles);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(Stream source, string destinationDirectoryName, bool overwriteFiles, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(source, Here.At(destinationDirectoryName), overwriteFiles, cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(Stream source, string destinationDirectoryName, Encoding? entryNameEncoding, bool overwriteFiles, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(source, Here.At(destinationDirectoryName), entryNameEncoding, overwriteFiles, cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(Stream source, string destinationDirectoryName, Encoding? entryNameEncoding, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(source, Here.At(destinationDirectoryName), entryNameEncoding, cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(Stream source, string destinationDirectoryName, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(source, Here.At(destinationDirectoryName), cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(string sourceArchiveFileName, string destinationDirectoryName, bool overwriteFiles, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName), overwriteFiles, cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(string sourceArchiveFileName, string destinationDirectoryName, Encoding? entryNameEncoding, bool overwriteFiles, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName), entryNameEncoding, overwriteFiles, cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(string sourceArchiveFileName, string destinationDirectoryName, Encoding? entryNameEncoding, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName), entryNameEncoding, cancellationToken);

    [InsteadOf(typeof(ZipFile), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(string sourceArchiveFileName, string destinationDirectoryName, CancellationToken cancellationToken) => ZipFile.ExtractToDirectoryAsync(Here.At(sourceArchiveFileName), Here.At(destinationDirectoryName), cancellationToken);

    [InsteadOf(typeof(ZipFile), "Open")]
    public static ZipArchive Open(string archiveFileName, ZipArchiveMode mode) => ZipFile.Open(Here.At(archiveFileName), mode);

    [InsteadOf(typeof(ZipFile), "Open")]
    public static ZipArchive Open(string archiveFileName, ZipArchiveMode mode, Encoding? entryNameEncoding) => ZipFile.Open(Here.At(archiveFileName), mode, entryNameEncoding);

    [InsteadOf(typeof(ZipFile), "OpenAsync")]
    public static Task<ZipArchive> OpenAsync(string archiveFileName, ZipArchiveMode mode, Encoding? entryNameEncoding, CancellationToken cancellationToken) => ZipFile.OpenAsync(Here.At(archiveFileName), mode, entryNameEncoding, cancellationToken);

    [InsteadOf(typeof(ZipFile), "OpenAsync")]
    public static Task<ZipArchive> OpenAsync(string archiveFileName, ZipArchiveMode mode, CancellationToken cancellationToken) => ZipFile.OpenAsync(Here.At(archiveFileName), mode, cancellationToken);

    [InsteadOf(typeof(ZipFile), "OpenRead")]
    public static ZipArchive OpenRead(string archiveFileName) => ZipFile.OpenRead(Here.At(archiveFileName));

    [InsteadOf(typeof(ZipFile), "OpenReadAsync")]
    public static Task<ZipArchive> OpenReadAsync(string archiveFileName, CancellationToken cancellationToken) => ZipFile.OpenReadAsync(Here.At(archiveFileName), cancellationToken);

    [InsteadOf(typeof(ZipFileExtensions), "CreateEntryFromFile")]
    public static ZipArchiveEntry CreateEntryFromFile(ZipArchive destination, string sourceFileName, string entryName) => ZipFileExtensions.CreateEntryFromFile(destination, Here.At(sourceFileName), entryName);

    [InsteadOf(typeof(ZipFileExtensions), "CreateEntryFromFile")]
    public static ZipArchiveEntry CreateEntryFromFile(ZipArchive destination, string sourceFileName, string entryName, CompressionLevel compressionLevel) => ZipFileExtensions.CreateEntryFromFile(destination, Here.At(sourceFileName), entryName, compressionLevel);

    [InsteadOf(typeof(ZipFileExtensions), "CreateEntryFromFileAsync")]
    public static Task<ZipArchiveEntry> CreateEntryFromFileAsync(ZipArchive destination, string sourceFileName, string entryName, CompressionLevel compressionLevel, CancellationToken cancellationToken) => ZipFileExtensions.CreateEntryFromFileAsync(destination, Here.At(sourceFileName), entryName, compressionLevel, cancellationToken);

    [InsteadOf(typeof(ZipFileExtensions), "CreateEntryFromFileAsync")]
    public static Task<ZipArchiveEntry> CreateEntryFromFileAsync(ZipArchive destination, string sourceFileName, string entryName, CancellationToken cancellationToken) => ZipFileExtensions.CreateEntryFromFileAsync(destination, Here.At(sourceFileName), entryName, cancellationToken);

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToDirectory")]
    public static void ExtractToDirectory(ZipArchive source, string destinationDirectoryName) => ZipFileExtensions.ExtractToDirectory(source, Here.At(destinationDirectoryName));

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToDirectory")]
    public static void ExtractToDirectory(ZipArchive source, string destinationDirectoryName, bool overwriteFiles) => ZipFileExtensions.ExtractToDirectory(source, Here.At(destinationDirectoryName), overwriteFiles);

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(ZipArchive source, string destinationDirectoryName, bool overwriteFiles, CancellationToken cancellationToken) => ZipFileExtensions.ExtractToDirectoryAsync(source, Here.At(destinationDirectoryName), overwriteFiles, cancellationToken);

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToDirectoryAsync")]
    public static Task ExtractToDirectoryAsync(ZipArchive source, string destinationDirectoryName, CancellationToken cancellationToken) => ZipFileExtensions.ExtractToDirectoryAsync(source, Here.At(destinationDirectoryName), cancellationToken);

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToFile")]
    public static void ExtractToFile(ZipArchiveEntry source, string destinationFileName) => ZipFileExtensions.ExtractToFile(source, Here.Into(destinationFileName));

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToFile")]
    public static void ExtractToFile(ZipArchiveEntry source, string destinationFileName, bool overwrite) => ZipFileExtensions.ExtractToFile(source, Here.Into(destinationFileName), overwrite);

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToFileAsync")]
    public static Task ExtractToFileAsync(ZipArchiveEntry source, string destinationFileName, bool overwrite, CancellationToken cancellationToken) => ZipFileExtensions.ExtractToFileAsync(source, Here.Into(destinationFileName), overwrite, cancellationToken);

    [InsteadOf(typeof(ZipFileExtensions), "ExtractToFileAsync")]
    public static Task ExtractToFileAsync(ZipArchiveEntry source, string destinationFileName, CancellationToken cancellationToken) => ZipFileExtensions.ExtractToFileAsync(source, Here.Into(destinationFileName), cancellationToken);
}
