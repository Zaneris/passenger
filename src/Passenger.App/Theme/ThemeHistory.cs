using Passenger.App.Theme;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>A copy of a source's file taken from its git history in place of the one its main branch holds, which this
/// Passenger refuses: when the commit it is at was made, and the files beside it as they stood there.</summary>
public sealed class ThemeCopy(ThemeHistory history, string commit, DateTimeOffset when)
{
    /// <summary>When the commit the copy is at was made.</summary>
    public DateTimeOffset When => when;

    /// <summary>A file of the source as it stood at the copy's commit (a picture beside it), by its path in the source, at
    /// most <paramref name="most"/> bytes, or why not.</summary>
    public Task<(byte[]? Bytes, Words? Why)> BytesAsync(string path, long most, CancellationToken cancel) => history.BytesAtAsync(commit, when, path, most, cancel);
}

/// <summary>Where a theme source's file this Passenger refuses (one of another format, a value of a kind it does not take,
/// a broken one) is looked for in an older copy it reads: the source's git history, a repository's fetched into the state's
/// cache as a blobless partial clone (<see cref="Git.FetchHistoryAsync"/>) once for each read however many files ask, a
/// folder's in the checkout it is in. The commits that changed the file are walked from the main branch's, newest first,
/// each copy read through <see cref="ThemeFiles"/> until one is taken; a repository's walk is kept for that commit, so it is
/// made once a commit. A web address has no history. One for each read of a source; any thread.</summary>
public sealed class ThemeHistory
{
    private readonly ThemeSource source;
    private readonly Lazy<Task<Found>> found;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Words?> heldBack = new(StringComparer.Ordinal);

    public ThemeHistory(ThemeSource source)
    {
        this.source = source;
        found = new Lazy<Task<Found>>(() => FindAsync(source));
    }

    /// <summary>Where the history is read: the repository, the commit walked from, the source's folder in it ("" or ending in
    /// /), and the address a repository's copies are fetched from, none for a checkout's own.</summary>
    private sealed record Place(string Repository, string Head, string Prefix, string? Address);

    /// <summary>What looking for the history came to: where it is; or why it could not be read; or that git, which would read
    /// it, is not here; or none of these for a source with no history.</summary>
    private sealed record Found(Place? Place, Words? Unread, bool WantsGit);

    /// <summary>The files it was asked for whose earlier copies could not be looked for, by their paths in the source, the
    /// index's among them, each with why the history could not be read: null where git, which would read it, is not here.</summary>
    public IReadOnlyDictionary<string, Words?> HeldBack => heldBack;

    /// <summary>A file of the source that <paramref name="read"/> refused, as <paramref name="refused"/> says: the newest
    /// older copy it takes, with its bytes and where it was taken; else the refusal, saying what the history came to where
    /// the source has one, a file whose history could not be read its own refusal (<see cref="HeldBack"/>, said once for all).</summary>
    public async Task<(ThemeRead<T> Read, byte[]? Bytes, ThemeCopy? Copy)> OlderAsync<T>(string path, Words refused, Func<byte[], ThemeRead<T>> read,
        CancellationToken cancel) where T : class
    {
        Found history = await found.Value;
        if (history.Place is not { } at)
        {
            return history.WantsGit || history.Unread is not null ? Held(history.Unread) : Refused(refused);
        }
        string named = at.Prefix + path;
        if (at.Address is not null && await Git.TakenAsync(at.Repository, named, cancel) is { } kept && kept.Walked == at.Head)
        {
            if (kept.Taken is not { } commit)
            {
                return Refused(ThemeWords.NoEarlierCopy(refused));
            }
            (byte[]? bytes, _, _) = await Git.CopyAtAsync(at.Repository, commit, named, ThemeFiles.MostBytes, at.Address, cancel);
            if (bytes is not null && read(bytes) is { Read: not null } again && await Git.CommittedAsync(at.Repository, commit, cancel) is { } made)
            {
                return (again, bytes, new ThemeCopy(this, commit, made));
            }
        }
        (IReadOnlyList<(string Commit, DateTimeOffset When)>? commits, Words? unwalked) = await Git.ChangesOfAsync(at.Repository, at.Head, named, cancel);
        if (commits is null)
        {
            return Held(unwalked ?? Words.Verbatim(string.Empty));
        }
        if (commits.Count == 0)
        {
            // A file its history never held has no older copy.
            return Refused(refused);
        }
        foreach ((string commit, DateTimeOffset when) in commits)
        {
            (byte[]? bytes, _, Words? unread) = await Git.CopyAtAsync(at.Repository, commit, named, ThemeFiles.MostBytes, at.Address, cancel);
            if (unread is not null)
            {
                return Held(unread);
            }
            if (bytes is not null && read(bytes) is { Read: not null } taken)
            {
                await KeepAsync(at, named, commit, cancel);
                return (taken, bytes, new ThemeCopy(this, commit, when));
            }
        }
        await KeepAsync(at, named, null, cancel);
        return Refused(ThemeWords.NoEarlierCopy(refused));

        static (ThemeRead<T>, byte[]?, ThemeCopy?) Refused(Words why) => (new ThemeRead<T>(null, why, []), null, null);

        (ThemeRead<T>, byte[]?, ThemeCopy?) Held(Words? why)
        {
            heldBack[path] = why;
            return Refused(refused);
        }
    }

    /// <summary>A file of the source as it stood at a commit, as <see cref="ThemeCopy.BytesAsync"/> reads it.</summary>
    internal async Task<(byte[]? Bytes, Words? Why)> BytesAtAsync(string commit, DateTimeOffset when, string path, long most, CancellationToken cancel)
    {
        Words file = ThemeWords.FileOf(source.Shown, path);
        Words lacks = ThemeWords.CopyLacks(source.Shown, path, Moments.Words(when, MomentParts.Day));
        if ((await found.Value).Place is not { } at)
        {
            return (null, lacks);
        }
        (byte[]? bytes, long size, Words? why) = await Git.CopyAtAsync(at.Repository, commit, at.Prefix + path, most, at.Address, cancel);
        return bytes is not null ? (bytes, null)
            : why is not null ? (null, ThemeWords.Unread(file, why))
            : size > most ? (null, ThemeWords.FileTooLarge(file, Sizes.Words(size), Sizes.Words(most)))
            : (null, lacks);
    }

    /// <summary>What a repository's walk took, kept for the commit it walked from; a checkout's is walked again each time, as
    /// nothing of Passenger's is written in it.</summary>
    private static async Task KeepAsync(Place at, string named, string? taken, CancellationToken cancel)
    {
        if (at.Address is not null && await Git.TakeAsync(at.Repository, named, at.Head, taken, cancel) is { } unkept)
        {
            IdeErrors.Write($"Themes: what the history of {named} came to could not be kept: {unkept.English}");
        }
    }

    /// <summary>Where a source's history is read, a repository's fetched first.</summary>
    private static async Task<Found> FindAsync(ThemeSource source)
    {
        string? address = source.HistoryAddress;
        string? folder = address is null && source.Reached is { Kind: ThemeSourceKind.Folder } reached ? reached.Name : null;
        if (address is null && folder is null)
        {
            return new Found(null, null, false);
        }
        if (await Programs.GitAsync() is null)
        {
            // A folder in no checkout has no history git would read.
            return new Found(null, null, folder is null || FoldersUp.From(folder).Any(f => FoldersUp.Found(f, ".git") is not null));
        }
        if (folder is not null)
        {
            if (await Git.CheckoutOfAsync(folder, CancellationToken.None) is not { } checkout)
            {
                return new Found(null, null, false);
            }
            (string? head, Words? unread) = await Git.CommitOfAsync(checkout.Top, "HEAD", CancellationToken.None);
            return head is null ? new Found(null, unread, false) : new Found(new Place(checkout.Top, head, checkout.Prefix, null), null, false);
        }
        string kept = State.StateStore.Cache("theme-history", source.KeptFolder, FileNames.Hash(address!, 12));
        (string? fetched, Words? why) = await Git.FetchHistoryAsync(address!, kept, CancellationToken.None);
        return fetched is null ? new Found(null, why ?? Words.Verbatim(string.Empty), false) : new Found(new Place(kept, fetched, string.Empty, address), null, false);
    }
}
