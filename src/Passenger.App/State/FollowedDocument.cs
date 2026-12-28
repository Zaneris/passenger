using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.State;

/// <summary>A document in a folder's .passenger, which others write too (a pull, a teammate's change checked out), followed as
/// its file changes: read again with this side's own changes over it, and told of where it holds other than what was there.
/// This side's writes are known to the watch before they land; a file half written or that does not read leaves the value as
/// it is, said once, and one another program holds is read once it lets go. A UI-thread object of whoever holds the document.</summary>
public sealed class FollowedDocument<T> : IDisposable
    where T : class, IStateDocument<T>, new()
{
    private readonly StateDocument<T> document;
    private readonly WatchedFile watched;
    private bool disposed;

    /// <summary>Follows a document's file, its watch said in the log as <paramref name="owner"/>'s.</summary>
    public FollowedDocument(StateDocument<T> document, string owner)
    {
        this.document = document;
        watched = new WatchedFile(document.Path, owner, _ =>
        {
            UiThread.Post(ReadAgain);
            return true;
        }, makesFolder: false);
        document.Wrote += Saw;
    }

    /// <summary>The file changed by another program, its value taken in.</summary>
    public event EventHandler? Changed;

    /// <summary>Looks again whether the file moved since it was last read, as a window comes in front.</summary>
    public void LookAgain() => watched.LookAgain();

    /// <summary>The file as this side just wrote it, on the writing thread: no change for a look to read again.</summary>
    private void Saw(FileStamp stamp) => watched.Saw(stamp);

    private void ReadAgain()
    {
        if (disposed)
        {
            return;
        }
        bool changed = document.Reread();
        watched.Taken(!document.RereadRefused);
        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        disposed = true;
        document.Wrote -= Saw;
        watched.Dispose();
    }
}
