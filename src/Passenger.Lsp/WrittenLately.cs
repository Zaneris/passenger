using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.Lsp;

/// <summary>The documents of a server's solution it may hold as they were, found a moment after it was asked: those written
/// on disk since a time or gone since, and those heard changed that no command has yet seen it hold as the disk has them
/// (<see cref="WatchedFiles.Changing"/>), however long ago, each with the fingerprint of the text it holds. A command
/// settles those (<see cref="Settle"/>) once it has judged them; a look that only follows them settles none.</summary>
public sealed class WrittenLately
{
    private readonly LanguageServer server;
    private readonly IReadOnlyList<string> asked;
    private readonly long asOf;

    private WrittenLately(IReadOnlyList<DocumentWritten> written, IReadOnlyList<TextHeld> changed, LanguageServer server, IReadOnlyList<string> asked, long asOf)
    {
        Written = written;
        Changed = changed;
        this.server = server;
        this.asked = asked;
        this.asOf = asOf;
    }

    /// <summary>The documents written on disk since the time asked, or gone since.</summary>
    public IReadOnlyList<DocumentWritten> Written { get; }

    /// <summary>The documents heard changed, with the fingerprint of each text the server holds.</summary>
    public IReadOnlyList<TextHeld> Changed { get; }

    /// <summary>The number of the latest change heard as this was asked: a look after it that follows the files written,
    /// settling none, asks of those heard since alone (<see cref="WatchedFiles.ChangingAfter"/>).</summary>
    public long AsOf => asOf;

    /// <summary>Lets go of the files heard changed but those the command waits for (<paramref name="behind"/>), those the
    /// server was found holding otherwise than the disk among them (<paramref name="unread"/>) only after a while
    /// (<see cref="WatchedFiles.Settle"/>).</summary>
    public void Settle(IReadOnlyCollection<string> behind, IReadOnlyCollection<string> unread) => server.WatchedFiles.Settle(asked, asOf, behind, unread);

    /// <summary>Counts the server's answers moved (<see cref="LanguageServer.Changes"/>) once a look has seen it hold as the
    /// disk has them documents found here: it takes a file in a while after it is told the file changed, so a pull asked
    /// between the two counts as asked after the change and answers of the text before it.</summary>
    public void TookIn() => server.AnswersMoved();

    /// <summary>Asks the server of the documents written since a time and of those heard changed: every one, or with
    /// <paramref name="heardAfter"/> those heard after that change alone.</summary>
    internal static async Task<WrittenLately> AskAsync(LanguageServer server, DateTime since, long? heardAfter, CancellationToken cancel)
    {
        (IReadOnlyList<string> changing, long asOf) = heardAfter is { } after ? server.WatchedFiles.ChangingAfter(after) : server.WatchedFiles.Changing();
        WrittenFound found = await RoslynExtension.AskWorkspaceAsync<WrittenFound>(server, Handlers.DocumentsWritten, new WrittenAsked(since, changing), cancel)
            .ConfigureAwait(false);
        return new WrittenLately(found.Documents, found.Changed, server, changing, asOf);
    }
}

/// <summary>Whether a text the server holds, by its fingerprint (<see cref="TextHash"/>), is a file's on disk.</summary>
public static class HeldTexts
{
    /// <summary>Whether a file's text on disk is the one of this fingerprint, read as Passenger reads it or as the server
    /// may: as UTF-8 whatever the bytes (Roslyn's fallback off Windows). Null when it cannot be read.</summary>
    public static bool? OnDisk(string path, string hash)
    {
        byte[] bytes;
        try
        {
            bytes = FileText.Read(path);
        }
        catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return FileText.FromBytes(bytes, null, () => EditorConfig.For(path).Charset) is not { } disk || TextHash.Of(disk.Text) == hash
            || TextHash.Of(new System.Text.UTF8Encoding(false).GetString(bytes).TrimStart('﻿')) == hash;
    }
}
