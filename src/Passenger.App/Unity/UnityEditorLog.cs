using System.Text;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Unity;

/// <summary>The log file a Unity editor writes, followed into a console where the editor has no Passenger package linked to
/// tell its console's messages: its last lines first, then each whole line as the editor adds it, from the start again
/// where a new editor began the file afresh, off the window's thread; let go of once the console shows something else.</summary>
internal sealed class UnityEditorLog : IDisposable
{
    /// <summary>How much of the log's end is shown first.</summary>
    private const int LastBytes = 32 * 1024;

    private readonly string path;
    private readonly ConsoleSink console;
    private readonly Func<bool> shown;
    private readonly Lock reading = new();
    private readonly WatchedFile watched;
    private long offset;
    private bool disposed;

    /// <summary>Follows the log at <paramref name="path"/> into <paramref name="console"/> from its last lines on, while
    /// <paramref name="shown"/> answers true on the window's thread.</summary>
    public UnityEditorLog(string path, ConsoleSink console, Func<bool> shown)
    {
        this.path = path;
        this.console = console;
        this.shown = shown;
        offset = Math.Max(0, (FileStamp.Of(path)?.Length ?? 0) - LastBytes);
        bool partial = offset > 0;
        IdeErrors.Observe(BackgroundWork.Run(() => Read(partial)));
        watched = new WatchedFile(path, "Unity's editor log", _ => Read(skipPartial: false), asSeen: true);
    }

    /// <summary>The log followed.</summary>
    public string Path => path;

    /// <summary>Reads what the editor added since the last read, whole lines alone, off the window's thread, and writes it
    /// on the window's thread while the console still shows the log, which is let go of once it does not.</summary>
    private bool Read(bool skipPartial)
    {
        string? text = null;
        lock (reading)
        {
            if (disposed)
            {
                return true;
            }
            try
            {
                using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (file.Length < offset)
                {
                    // A new editor began the file afresh.
                    offset = 0;
                }
                file.Position = offset;
                byte[] added = new byte[file.Length - offset];
                file.ReadExactly(added);
                int start = skipPartial ? Array.IndexOf(added, (byte)'\n') + 1 : 0;
                int end = Array.LastIndexOf(added, (byte)'\n') + 1;
                text = end > start ? Encoding.UTF8.GetString(added, start, end - start) : null;
                offset += Math.Max(end, start);
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // The editor has not begun its log yet, or moved it aside: the next change is read.
            }
        }
        if (text is not null)
        {
            UiThread.Post(() =>
            {
                if (shown())
                {
                    console.Write(text);
                }
                else
                {
                    Dispose();
                }
            });
        }
        return true;
    }

    public void Dispose()
    {
        lock (reading)
        {
            disposed = true;
        }
        watched.Dispose();
    }
}
