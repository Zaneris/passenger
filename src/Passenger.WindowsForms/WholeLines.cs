using System.Diagnostics;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>A file written or added to by whole lines, each ended as the app's are (<see cref="LineEnds"/>), asked of where the path is here (<see cref="Here"/>).</summary>
[DebuggerNonUserCode]
internal static class WholeLines
{
    private const int Room = 4096;

    /// <summary>What .NET writes a text file in where the app names no encoding.</summary>
    public static readonly Encoding Letters = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static void Write(string path, FileMode mode, IEnumerable<string> contents, Encoding encoding)
    {
        using StreamWriter to = Open(path, mode, contents, encoding, FileOptions.None);
        foreach (string line in contents)
        {
            to.WriteLine(line);
        }
    }

    public static Task WriteAsync(string path, FileMode mode, IEnumerable<string> contents, Encoding encoding, CancellationToken cancel) =>
        cancel.IsCancellationRequested ? Task.FromCanceled(cancel) : WriteAsync(Open(path, mode, contents, encoding, FileOptions.Asynchronous), contents, cancel);

    private static async Task WriteAsync(StreamWriter to, IEnumerable<string> contents, CancellationToken cancel)
    {
        await using (to.ConfigureAwait(false))
        {
            foreach (string line in contents)
            {
                await to.WriteLineAsync(line.AsMemory(), cancel).ConfigureAwait(false);
            }
            await to.FlushAsync(cancel).ConfigureAwait(false);
        }
    }

    private static StreamWriter Open(string path, FileMode mode, IEnumerable<string> contents, Encoding encoding, FileOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(encoding);
        ArgumentNullException.ThrowIfNull(contents);
        return LineEnds.Windows(new StreamWriter(new FileStream(Here.Into(path), mode, FileAccess.Write, FileShare.Read, Room, options), encoding));
    }
}
