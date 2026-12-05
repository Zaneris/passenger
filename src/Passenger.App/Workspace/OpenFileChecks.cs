using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Workspace;

/// <summary>Each open file a check of Passenger's own takes (<see cref="Follow"/>), checked as it opens, again once its
/// typing pauses, and as what it is read against changes (<see cref="Changed"/>, <see cref="CheckAll"/>): every run held as
/// the file's check (<see cref="OpenDocument.Checking"/>), so an agent's diagnostics waits for marks of the text as it
/// stands, and the marks the newest check's (<see cref="Begin"/>), whatever order its checks end in, until it lets the file
/// go. What it keeps of each file is a <typeparamref name="TKept"/>. A UI-thread object.</summary>
internal abstract class OpenFileChecks<TKept>(TimeSpan settle) : IDisposable where TKept : class
{
    private readonly Dictionary<OpenDocument, Followed> documents = [];

    /// <summary>Who checks an open file it takes, as an agent is told while the check is under way, and what it keeps of the
    /// file from now on; null for a file it takes no part in.</summary>
    protected abstract (string Checker, TKept Kept)? Follow(OpenDocument document);

    /// <summary>An open file checked as its text stands, its marks shown where they still stand for it (<see cref="Show"/>).</summary>
    protected abstract Task CheckAsync(OpenDocument document, TKept kept);

    /// <summary>What it kept of a file it lets go is let go too.</summary>
    protected virtual void LetGo(OpenDocument document, TKept kept)
    {
    }

    /// <summary>An edit of a file it checks, heard as it is made, before the file's pause starts again.</summary>
    protected virtual void Edited(TKept kept, DocumentChangedEventArgs e)
    {
    }

    public void Attach(OpenDocument document)
    {
        UiThread.Check();
        if (documents.ContainsKey(document) || Follow(document) is not (string checker, TKept kept))
        {
            return;
        }
        Debounce pause = new(settle, () => CheckAsync(document, kept), () => document.Checking(checker));
        Followed followed = new(checker, kept, pause, (_, e) =>
        {
            Edited(kept, e);
            pause.Restart();
        });
        documents[document] = followed;
        document.Text.Changed += followed.Typed;
        IdeErrors.Observe(HeldAsync(document, followed));
    }

    /// <summary>Who marks an open file, as an agent is told while the check is under way; null for one this takes no part in.</summary>
    public string? CheckOf(OpenDocument document) => documents.TryGetValue(document, out Followed? followed) ? followed.Checker : null;

    public void Detach(OpenDocument document)
    {
        UiThread.Check();
        if (documents.Remove(document, out Followed? gone))
        {
            document.Text.Changed -= gone.Typed;
            gone.Pause.Stop();
            LetGo(document, gone.Kept);
            if (document.Markers.Count > 0)
            {
                document.Markers = [];
            }
        }
    }

    /// <summary>What the open files are read against changed: each checked again once such changes and its typing pause,
    /// held as its check meanwhile.</summary>
    public void Changed() => Changed(_ => true);

    /// <summary>What the open files it keeps <paramref name="which"/> of are read against changed: each of them checked again
    /// once such changes and its typing pause.</summary>
    protected void Changed(Func<TKept, bool> which)
    {
        UiThread.Check();
        foreach (Followed followed in documents.Values.Where(f => which(f.Kept)))
        {
            followed.Pause.Restart();
        }
    }

    /// <summary>Its checks end with the window's session: every file let go, so none it keeps open is checked again by it.</summary>
    public void Dispose()
    {
        foreach (OpenDocument document in documents.Keys.ToList())
        {
            Detach(document);
        }
    }

    /// <summary>Each open file checked again now.</summary>
    protected void CheckAll()
    {
        UiThread.Check();
        foreach ((OpenDocument document, Followed followed) in documents.ToList())
        {
            IdeErrors.Observe(HeldAsync(document, followed));
        }
    }

    /// <summary>What it keeps of an open file it checks; null for one it does not.</summary>
    protected TKept? KeptOf(OpenDocument document) => documents.TryGetValue(document, out Followed? followed) ? followed.Kept : null;

    /// <summary>What a check of an open file read as it began: its text's version, and which of the file's checks it is.</summary>
    protected readonly record struct Reading(int Version, int Check);

    /// <summary>A check of an open file begins, as it reads the text and what the text is read against: a check begun
    /// before it no longer stands (<see cref="Stands"/>), however late it ends, as what it read may have changed since.</summary>
    protected Reading Begin(OpenDocument document) =>
        new(document.Text.Version, documents.TryGetValue(document, out Followed? followed) ? ++followed.Begun : 0);

    /// <summary>Whether a check's reading stands for its file: the file checked still, its text the version the check read,
    /// and no later check of it begun.</summary>
    protected bool Stands(OpenDocument document, Reading reading) =>
        documents.TryGetValue(document, out Followed? followed) && document.Text.Version == reading.Version && followed.Begun == reading.Check;

    /// <summary>A check's marks of an open file, where its reading stands (<see cref="Stands"/>); whether they stand for it.</summary>
    protected bool Show(OpenDocument document, Reading reading, IReadOnlyList<Marker> marks)
    {
        if (!Stands(document, reading))
        {
            return false;
        }
        document.Markers = marks;
        return true;
    }

    private async Task HeldAsync(OpenDocument document, Followed followed)
    {
        using OpenDocument.CheckHold hold = document.Checking(followed.Checker);
        await CheckAsync(document, followed.Kept);
    }

    /// <summary>A file it checks: who checks it, what it keeps of it, its typing's pause, and how many of its checks have begun.</summary>
    private sealed record Followed(string Checker, TKept Kept, Debounce Pause, EventHandler<DocumentChangedEventArgs> Typed)
    {
        public int Begun { get; set; }
    }
}

/// <summary>For a test: a check of an open file held once it has read what it checks, until let go, so a later check can
/// begin and end before it: whether it has reached its hold.</summary>
public sealed class CheckHold : IDisposable
{
    private readonly TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource let = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool Reached => reached.Task.IsCompleted;

    /// <summary>The check reached its hold: what it waits for.</summary>
    internal Task HoldAsync()
    {
        reached.TrySetResult();
        return let.Task;
    }

    public void Dispose() => let.TrySetResult();
}
