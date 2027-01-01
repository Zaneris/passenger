using System.Diagnostics;
using System.Text.Json;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Held = System.Func<System.Collections.Generic.IReadOnlyList<string>,
    System.Threading.Tasks.Task<System.Collections.Generic.IReadOnlyList<Passenger.Roslyn.Extension.TextHeld>>>;
using Written = System.Func<System.DateTime, System.Threading.Tasks.Task<Passenger.Lsp.WrittenLately>>;

namespace Passenger.App.CSharp;

/// <summary>Applies a workspace edit (a rename, a fix) across files: an open file is edited through its document, one undo
/// step per file and through the editor when it is the one showing; a file not open is edited on disk, keeping its
/// encoding and line endings; files the edit creates, renames or deletes are made so (a delete to the Trash), an open
/// one's tab going with it. An open file's edits are carried through what was typed since the request; one whose edited
/// text changed meanwhile, or that the server answered for another version, is left alone and named in <c>dropped</c>.</summary>
public static class WorkspaceEdits
{
    /// <summary>Every open document followed from now, for a request about to be sent; disposed once its answer is applied.</summary>
    public static Asked Track(EditorArea editors) => new(editors.Documents.ToDictionary(d => d, d => new ChangeTracker(d.Text)));

    /// <summary>Each file's text as a server's answer was made for it: an open file's as it was when the request was sent
    /// (<paramref name="asked"/>), else as the editor or the disk has it now (<see cref="ServerPlaces.Texts"/>).</summary>
    public static Func<string, TextSnapshot?> Answered(EditorArea editors, Asked? asked)
    {
        Func<string, TextSnapshot?> now = ServerPlaces.Texts(editors);
        return path => asked?.Trackers.FirstOrDefault(t => t.Key.Path == path).Value?.Snapshot ?? now(path);
    }

    /// <summary>How long after a file changes on disk the language server may still hold it as it was: it reads a file
    /// not open again only once the folder's watcher has told it of the change.</summary>
    public static readonly TimeSpan Catching = TimeSpan.FromSeconds(2);

    /// <summary>Why an edit the language server worked out must not be applied to the files not open it changes, but those it
    /// <paramref name="made"/> empty for it, or to any, worked out from files it reads from disk (<paramref name="read"/>): one
    /// written since the request was sent (<paramref name="since"/>), or a moment before, or one whose text the server holds is
    /// not the disk's; null when each is as the server read it. A command's <paramref name="patience"/> works it out again once
    /// the server has read those written before the request, and any other file not open of its solution written or deleted then.</summary>
    public static Task<Words?> StaleAsync(EditorArea editors, LspDocument? server, JsonElement edit, DateTime? since, Patience? patience = null,
        IReadOnlyCollection<string>? made = null, IReadOnlyCollection<string>? read = null) =>
        StaleAsync(editors, server is null ? null : paths => server.HeldTextsAsync(paths), edit, since, patience, made,
            server is null ? null : after => server.WrittenSinceAsync(after), read);

    /// <summary>As <see cref="StaleAsync(EditorArea, LspDocument?, JsonElement, DateTime?, Patience?, IReadOnlyCollection{string}?, IReadOnlyCollection{string}?)"/>,
    /// the server's texts asked of its session (<paramref name="held"/>, null for a server with none to tell), and the files of
    /// its solution written or gone since a time (<paramref name="elsewhere"/>, null for one that cannot say), and the files
    /// its answer comes from that it reads from disk, open here or not (<paramref name="read"/>).</summary>
    public static async Task<Words?> StaleAsync(EditorArea editors, Held? held, JsonElement edit, DateTime? since, Patience? patience = null,
        IReadOnlyCollection<string>? made = null, Written? elsewhere = null, IReadOnlyCollection<string>? read = null)
    {
        HashSet<string> edited = [.. Shapes.WorkspaceEdit(edit).Where(c => c.Operation is null).Select(c => DocumentUris.ToPath(c.Uri))];
        // Gone, however long ago, and neither made nor moved there by the edit: the server holds it as it was.
        HashSet<string> coming = [.. Shapes.WorkspaceEdit(edit).Where(c => c.Operation is not null).Select(c => Resource.Read(c.Operation!.Value)).Select(r => r.To ?? r.Path)];
        List<string> gone = [.. edited.Where(p => !coming.Contains(p) && made?.Contains(p) != true && editors.Documents.All(d => d.Path != p) && !File.Exists(p))];
        if (gone.Count > 0)
        {
            Words deleted = Words.Verbatim(Path.GetFileName(gone[0]));
            return patience?.Behind(gone, held, AssistWords.DeletedAsAsked(deleted), AssistWords.DeletedStillHeld(deleted, Durations.Words(Patience.Limit)))
                ?? AssistWords.DeletedHeld(deleted);
        }
        // With the files written for the command to wait for, which the server must have read as they are, in the edit or not.
        List<string> closed = [.. edited.Concat(patience?.Awaited ?? []).Distinct()
            .Where(p => editors.Documents.All(d => d.Path != p) && File.Exists(p) && made?.Contains(p) != true)
            .Concat((read ?? []).Where(File.Exists)).Distinct()];
        // One the command saw the server hold as the disk has it, unwritten since, has had its moment.
        List<(string Path, DateTime At)> written = [.. closed.Select(p => (Path: p, At: File.GetLastWriteTimeUtc(p)))
            .Where(f => since is { } sent && f.At > sent - Catching && patience?.Trusts(f.Path) != true)];
        // Written once the server was asked, its answer may be from the text before, whatever it holds by now.
        if (written.FirstOrDefault(f => patience is null || f.At > since) is { Path: { } meanwhile })
        {
            return ChangedMeanwhile(meanwhile);
        }
        if (written.Count > 0)
        {
            Words name = Words.Verbatim(Path.GetFileName(written[0].Path));
            return patience!.Behind([.. written.Select(f => f.Path)], held, AssistWords.ChangedBeforeAsked(name), AssistWords.ChangedBeforeAskedUnread(name, Durations.Words(Patience.Limit)));
        }
        if (patience is not null && since is { } request && await WrittenElsewhereAsync(editors, elsewhere, request - Catching, patience, made) is { Count: > 0 } outside)
        {
            Roslyn.Extension.DocumentWritten first = outside[0];
            Words name = Words.Verbatim(Path.GetFileName(first.Path));
            string deleted = first.Gone ? "true" : "false";
            return patience.Behind([.. outside.Select(d => d.Path)], held, AssistWords.ElsewhereBeforeAsked(name, deleted),
                AssistWords.ElsewhereBeforeAskedUnread(name, deleted, Durations.Words(Patience.Limit)));
        }
        if (closed.Count == 0 || held is null)
        {
            return null;
        }
        IReadOnlyList<Roslyn.Extension.TextHeld> texts;
        try
        {
            texts = await held(closed);
        }
        catch (LanguageServerFailed)
        {
            // A server without Passenger's extension: the files' times are all there is to go by.
            return null;
        }
        // Each file read off the window's thread, as an edit's reach is files of any size.
        List<(string Path, string Hash, bool? OnDisk)> compared = await BackgroundWork.Run(() => texts.Where(t => t.Hash is not null).Select(t => (t.Path, t.Hash!, HeldTexts.OnDisk(t.Path, t.Hash!))).ToList());
        // One the call trusts is also the text it was seen as: a write within the disk's clock tick keeps its time.
        List<string> unread = [.. compared.Where(t => t.OnDisk == false || patience?.AsSeen(t.Path, t.Hash) == false).Select(t => t.Path)];
        if (unread.Count > 0)
        {
            Words name = Words.Verbatim(Path.GetFileName(unread[0]));
            // A file only read from holds none of the edit's places, but what the server made of it (a XAML file's fields).
            string placed = edited.Contains(unread[0]) ? "true" : "false";
            Words said = AssistWords.NotTextRead(name, placed);
            return patience?.Behind(unread, held, said, AssistWords.StillNotTextRead(name, Durations.Words(Patience.Limit), placed)) ?? said;
        }
        return null;
    }

    /// <summary>A C# server's edit with its changes of what source generators made (a Razor component's code, which no file
    /// on disk holds) taken to the files the code is made from, as the extension places them
    /// (<see cref="Roslyn.Extension.Handlers.MadeEdits"/>), else why not, the edit then made nowhere. An edit of no document
    /// it neither finds on disk nor makes is answered as it is, nothing asked, as is one a server without the extension made.</summary>
    public static async Task<(JsonElement Edit, Words? Unplaced)> MadeFromAsync(EditorArea editors, LspDocument? server, JsonElement edit)
    {
        IReadOnlyList<FileEdits> changes = Shapes.WorkspaceEdit(edit);
        HashSet<string> coming = new([.. changes.Where(c => c.Operation is not null).Select(c => Resource.Read(c.Operation!.Value)).Select(r => r.To ?? r.Path)], PathNames.Comparer);
        List<FileEdits> made = [.. changes.Where(c => c.Operation is null && (DocumentUris.GeneratedName(c.Uri) is not null
            || (Uri.TryCreate(c.Uri, UriKind.Absolute, out Uri? uri) && uri.IsFile && DocumentUris.ToPath(c.Uri) is { } path
                && !coming.Contains(path) && editors.Find(path) is null && !File.Exists(path))))];
        if (made.Count == 0 || server is null)
        {
            return (edit, null);
        }
        Roslyn.Extension.MadeEditsPlaced placed;
        try
        {
            placed = await server.MadeEditsAsync([.. made.Select(c => new Roslyn.Extension.MadeDocumentEdits(c.Uri, [.. c.Edits.Select(e => new Roslyn.Extension.Edit(
                new Roslyn.Extension.Place(e.Range.Start.Line, e.Range.Start.Character), new Roslyn.Extension.Place(e.Range.End.Line, e.Range.End.Character), e.NewText))]))]);
        }
        catch (LanguageServerFailed)
        {
            // A server without Passenger's extension: what the edit names is judged as any file it names (StaleAsync).
            return (edit, null);
        }
        if (placed.Problem is { } problem)
        {
            return (edit, problem.Said);
        }
        return placed.Taken.Count == 0 ? (edit, null) : (TypeRename.With(TypeRename.Without(edit, placed.Taken), [.. placed.Files.Select(f => (PathNames.Canonical(f.Path),
            (IReadOnlyList<LspTextEdit>)[.. f.Edits.Select(e => new LspTextEdit(new LspRange(new LspPosition(e.Start.Line, e.Start.Character), new LspPosition(e.End.Line, e.End.Character)), e.Text))]))]), null);
    }

    /// <summary>Lets go of the files heard changed that the server holds as the disk has them, or holds no document of, asked
    /// before a command asks it so that what it works out is from them (<see cref="WatchedFiles.Settle"/>); those it holds
    /// otherwise are judged once it has answered (<see cref="StaleAsync(EditorArea, Held?, JsonElement, DateTime?, Patience?, IReadOnlyCollection{string}?, Written?)"/>).</summary>
    internal static async Task SettleAsync(RoslynSession session, CancellationToken cancel)
    {
        WatchedFiles watched = session.Server.WatchedFiles;
        (IReadOnlyList<string> changing, long asOf) = watched.Changing();
        if (changing.Count == 0)
        {
            return;
        }
        IReadOnlyList<Roslyn.Extension.TextHeld> texts;
        try
        {
            texts = await session.HeldTextsAsync(changing, cancel);
        }
        catch (LanguageServerFailed)
        {
            // A server without Passenger's extension: the files' times are all there is to go by.
            return;
        }
        // Each file read off the window's thread, as a change may reach files of any size.
        List<string> unread = await BackgroundWork.Run(() => texts.Where(t => t.Hash is { } hash && HeldTexts.OnDisk(t.Path, hash) != true).Select(t => t.Path).ToList());
        watched.Settle(changing, asOf, unread, unread);
    }

    /// <summary>The files of the server's solution it reads from disk (all but the open C# and Razor files, whose text it is
    /// given), but those an edit <paramref name="made"/>, that the server may hold as they were: each written on disk at or
    /// after a time, and each heard changed however long ago, that the command has not seen it hold as the disk has it, and
    /// each gone that it still holds; the rest heard changed are settled. None from a server that cannot say.</summary>
    private static async Task<List<Roslyn.Extension.DocumentWritten>> WrittenElsewhereAsync(EditorArea editors, Written? written, DateTime after, Patience patience,
        IReadOnlyCollection<string>? made)
    {
        if (written is null)
        {
            return [];
        }
        WrittenLately found;
        try
        {
            found = await written(after);
        }
        catch (LanguageServerFailed)
        {
            // A server without Passenger's extension: the edit's own files are all there is to go by.
            return [];
        }
        bool Reads(string path) => editors.Find(path) is not { Language.Service: Languages.LanguageService.CSharp } && made?.Contains(path) != true;
        List<Roslyn.Extension.TextHeld> heard = [.. found.Changed.Where(t => Reads(t.Path))];
        // Each file read off the window's thread, as a change may reach files of any size.
        List<(string Path, bool? OnDisk)> changed = await BackgroundWork.Run(() => heard.Select(t => (t.Path, HeldTexts.OnDisk(t.Path, t.Hash!))).ToList());
        // One held as the disk has it may have been read only once the server was asked, so it is waited for unless seen so before.
        List<string> unread = [.. changed.Where(c => c.OnDisk != true).Select(c => c.Path)];
        List<string> behind = [.. unread, .. changed.Where(c => c.OnDisk == true && !patience.Trusts(c.Path)).Select(c => c.Path)];
        found.Settle(behind, unread);
        HashSet<string> listed = new(PathNames.Comparer);
        return [.. found.Written.Concat(behind.Select(p => new Roslyn.Extension.DocumentWritten(p, Gone: !File.Exists(p))))
            .Where(d => listed.Add(d.Path) && Reads(d.Path) && (d.Gone || !patience.Trusts(d.Path)))];
    }

    /// <summary>The first file whose edits were placed in a text Passenger read (<see cref="PlacedEdits.Read"/>) that is no
    /// longer that text: an open file's as the request found it (<paramref name="asked"/>), what is typed since being carried
    /// through; another's as the disk has it now, read off the window's thread. Null when each is as read.</summary>
    public static async Task<string?> OutOfDateAsync(EditorArea editors, IReadOnlyList<PlacedEdits> files, Asked? asked)
    {
        List<PlacedEdits> closed = [];
        foreach (PlacedEdits file in files.Where(f => f.Read is not null))
        {
            if (editors.Find(file.Path) is not { HoldsText: true } open)
            {
                closed.Add(file);
            }
            else if ((asked?.Trackers.GetValueOrDefault(open)?.Snapshot ?? open.Text.Snapshot).ToString() != file.Read)
            {
                return file.Path;
            }
        }
        return closed.Count == 0 ? null : await BackgroundWork.Run(() => closed.FirstOrDefault(f => EditorArea.ReadText(f.Path) != f.Read)?.Path);
    }

    /// <summary>Why an edit is not made in a file not open written once its server was asked.</summary>
    private static Words ChangedMeanwhile(string path) => AssistWords.ChangedAsWorkedOut(Words.Verbatim(Path.GetFileName(path)));

    /// <summary>Why the files not open an edit changes must not take it now, asked before anything changes: one a write of
    /// is asked for or under way (an Undo's), or one written since its server was asked (<paramref name="asked"/>), where the
    /// places it gave may be where they were before; null when none is. One the command made or wrote itself is its own.</summary>
    private static Words? Overtaken(EditorArea editors, IReadOnlyList<FileEdits> changes, CommandHistory.Recording recording, Asked? asked)
    {
        foreach (string path in changes.Where(c => c.Operation is null).Select(c => DocumentUris.ToPath(c.Uri)).Distinct())
        {
            if (editors.Find(path) is not null || recording.Owns(path))
            {
                continue;
            }
            if (editors.Commands.IsWriting(path))
            {
                return AssistWords.BeingWritten(Words.Verbatim(Path.GetFileName(path)), editors.Commands.WritingNow ?? Words.Verbatim(string.Empty));
            }
            if (asked is { } sent && File.GetLastWriteTimeUtc(path) > sent.Since)
            {
                return ChangedMeanwhile(path);
            }
        }
        return null;
    }

    /// <summary>Writes a command's files not open and waits within its recording for those still landing
    /// (<see cref="CommandHistory.Recording.LandedAsync"/>: a file never written is left out of its Undo),
    /// <paramref name="waiting"/> told meanwhile which; one the disk refuses, or that never lands, throws
    /// <see cref="WorkspaceEditFailed"/> once all the command did is taken back (<see cref="CommandHistory.Recording.TakenBackAsync"/>).
    /// Whether any was landing.</summary>
    public static async Task<bool> LandedAsync(CommandHistory.Recording recording, Action<Words>? waiting)
    {
        bool landing = false;
        if (await recording.LandedAsync(said =>
            {
                landing = true;
                waiting?.Invoke(said);
            }) is [(string path, Exception refused), ..])
        {
            throw new WorkspaceEditFailed(await recording.TakenBackAsync(Unwritten(path, refused)));
        }
        return landing;
    }

    /// <summary>Throws <see cref="WorkspaceEditFailed"/> naming the file a command's writes stopped at, when the disk refused
    /// one (<see cref="CommandHistory.Recording.WriteAsync"/>), once all the command did is taken back.</summary>
    public static async Task WrittenAsync(CommandHistory.Recording recording, (string Path, Exception Refused)? refused)
    {
        if (refused is (string path, Exception error))
        {
            throw new WorkspaceEditFailed(await recording.TakenBackAsync(Unwritten(path, error)));
        }
    }

    /// <summary>What a change says of a file the disk would not take.</summary>
    internal static Words Unwritten(string path, Exception error) => AssistWords.NotWritten(Words.Verbatim(Path.GetFileName(path)), RefusedException.Of(error));

    /// <summary>The edit applied within a command its caller records, which writes the files not open off the window's thread
    /// and waits for them (<see cref="LandedAsync(CommandHistory.Recording, Action{Words}?)"/>): the open files edited and
    /// the operations made now, each file not open queued (<see cref="CommandHistory.Recording.Change"/>), one step of Undo.
    /// The number of files changed. Throws <see cref="WorkspaceEditFailed"/> when its operations cannot all be made or a file
    /// not open was overtaken (<see cref="Overtaken"/>), before anything changed, or when the disk refuses an operation.</summary>
    public static int ApplyAsCommand(EditorArea editors, JsonElement edit, CommandHistory.Recording recording, Asked? asked = null, List<string>? dropped = null)
    {
        IReadOnlyList<FileEdits> changes = Shapes.WorkspaceEdit(edit);
        if (Overtaken(editors, changes, recording, asked) is { } overtaken)
        {
            throw new WorkspaceEditFailed(overtaken);
        }
        recording.Naming(editors.Recording?.Invoke());
        if (Refusal(editors, changes) is { } refused)
        {
            throw new WorkspaceEditFailed(refused);
        }
        int files = 0;
        foreach (FileEdits change in changes)
        {
            if (change.Operation is { } operation)
            {
                try
                {
                    Operate(editors, Resource.Read(operation), recording);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    throw new WorkspaceEditFailed(RefusedException.Of(error));
                }
                files++;
                continue;
            }
            string path = DocumentUris.ToPath(change.Uri);
            if (editors.Find(path) is { } open)
            {
                recording.Watch(path);
                if (Placed(open, change, asked?.Trackers.GetValueOrDefault(open)) is not { } edits)
                {
                    dropped?.Add(open.Name);
                    continue;
                }
                ApplyTo(editors, open, edits);
            }
            else
            {
                IReadOnlyList<LspTextEdit> edits = change.Edits;
                recording.Change(path, text => Edited(path, text, edits));
            }
            files++;
        }
        return files;
    }

    /// <summary>A file not open's text with a server's edits made in it, in its own line breaks (one with none yet, a file
    /// just made among them, its .editorconfig's <c>end_of_line</c>, as the editor gives it) and indentation. Safe from any
    /// thread.</summary>
    internal static string Edited(string path, string text, IReadOnlyList<LspTextEdit> edits)
    {
        TextSnapshot snapshot = TextSnapshot.From(text);
        string eol = text.Contains('\n', StringComparison.Ordinal) ? TextDocument.DetectLineEnding(text) : (EditorConfig.For(path).EndOfLine ?? LineSeparator.LF).Held();
        return snapshot.Apply([.. Convert(snapshot, edits, eol, FileIndent.Of(path, text)).OrderBy(e => e.Start)]).ToString();
    }

    /// <summary>Edits in an open file's text as it is now: through the active editor when it is the file shown there, so
    /// its carets follow as typing's would, else to the document, one undo step.</summary>
    public static void ApplyTo(EditorArea editors, OpenDocument open, IReadOnlyList<TextEdit> edits)
    {
        if (open == editors.Active)
        {
            editors.CodeEditor.ApplyEdits(edits);
            return;
        }
        SelectionSet carets = open.Selections;
        open.Text.BreakUndoGroup();
        open.Text.Edit(edits, carets, TextEditing.MapThrough(carets, edits));
    }

    /// <summary>An open file's edits in its text as it is now: as answered when its text has not changed since, carried
    /// through what changed when it was asked for the version the request was, null when they no longer fit.</summary>
    private static List<TextEdit>? Placed(OpenDocument open, FileEdits change, ChangeTracker? asked)
    {
        string eol = open.Text.LineEnding;
        IndentOptions indent = open.Indentation.Options;
        if (change.Version is { } version && version == open.Text.Version)
        {
            return Convert(open.Text.Snapshot, change.Edits, eol, indent);
        }
        if (asked is null || (change.Version is { } answered && answered != asked.Version))
        {
            return change.Version is null ? Convert(open.Text.Snapshot, change.Edits, eol, indent) : null;
        }
        return Carried(asked, change.Edits, indent) is { } mapped ? [.. mapped] : null;
    }

    /// <summary>A server's edits answered for the text <paramref name="asked"/> began with, in its document's line breaks
    /// and <paramref name="indent"/>, carried onto the text as it is now; null when the code they change was edited meanwhile.</summary>
    public static IReadOnlyList<TextEdit>? Carried(ChangeTracker asked, IReadOnlyList<LspTextEdit> edits, IndentOptions indent) =>
        asked.Map(Convert(asked.Snapshot, edits, asked.Document.LineEnding, indent));

    /// <summary>LSP edits as the editor's, in one snapshot's offsets (its lines as the server counts them), sorted, their
    /// line breaks the file's own <paramref name="eol"/> (<see cref="LineEndings.Fit"/>): Roslyn writes the system's, CRLF
    /// on Windows, into any file; and the indentation they write in the file's own characters
    /// (<see cref="Indentation.Fit(TextSnapshot, IReadOnlyList{TextEdit}, IndentOptions)"/>), which Roslyn may not know
    /// when no .editorconfig gives it. An edit that comes to nothing once fitted is left out.</summary>
    public static List<TextEdit> Convert(TextSnapshot snapshot, IReadOnlyList<LspTextEdit> edits, string eol, IndentOptions indent)
    {
        ServerLines lines = ServerLines.Of(snapshot);
        return Indentation.Fit(snapshot, LineEndings.Fit(snapshot, edits.Select(e =>
        {
            int start = lines.OffsetOf(e.Range.Start);
            int end = lines.OffsetOf(e.Range.End);
            return new TextEdit(start, Math.Max(0, end - start), e.NewText);
        }), eol), indent);
    }

    /// <summary>Why an edit's file operations cannot all be made, found before any is: each is played over what the
    /// ones before it leave. The open files a rename moves, writes over or a delete takes are saved now, so their edits are
    /// what Undo puts back, and one that cannot be stops it here too; a read-only file is never written over, made, moved or
    /// deleted, one read-only by where it lies (a package's) saying so (<see cref="ReadOnlyFiles.Refused"/>).</summary>
    private static Words? Refusal(EditorArea editors, IReadOnlyList<FileEdits> changes)
    {
        // A read-only file would be refused halfway through, the files before it already changed.
        foreach (FileEdits change in changes.Where(c => c.Operation is null))
        {
            string path = DocumentUris.ToPath(change.Uri);
            if (ReadOnlyFiles.Refused(path, Path.GetFileName(path)) is { } placed)
            {
                return placed;
            }
            if (editors.Find(path) is { } open ? open.IsReadOnly : FileText.IsReadOnly(path))
            {
                // The build's own code is read-only in its tab alone: closed, the edit reaches it.
                return BuiltCode.Holds(path) ? Refusals.BuiltCodeOpen(Path.GetFileName(path)) : Refusals.ReadOnly(Words.Verbatim(Path.GetFileName(path)));
            }
        }
        Dictionary<string, bool> there = [];
        bool Exists(string path) => there.TryGetValue(path, out bool known) ? known : File.Exists(path) || Directory.Exists(path);
        foreach (Resource resource in changes.Select(c => c.Operation).OfType<JsonElement>().Select(Resource.Read))
        {
            foreach (string place in new[] { resource.Path, resource.To }.OfType<string>())
            {
                if (ReadOnlyFiles.Refused(place, Path.GetFileName(place)) is { } placed)
                {
                    return placed;
                }
            }
            bool overwrite = resource.Option("overwrite");
            bool ignored = !overwrite && resource.Option("ignoreIfExists");
            // A new name differing only in case is the same file on macOS and Windows, not one already there; on Linux it is another.
            bool taken = resource.To is { } to && Exists(to) && !PathNames.Same(to, resource.Path);
            switch (resource.Kind)
            {
                case "create" when overwrite && FileText.IsReadOnly(resource.Path):
                case "rename" when taken && overwrite && FileText.IsReadOnly(resource.To!):
                    return Refusals.ReadOnly(Words.Verbatim(Path.GetFileName(resource.To ?? resource.Path)));
                case "create" when Exists(resource.Path) && !overwrite && !ignored:
                case "rename" when taken && !ignored && (!overwrite || Directory.Exists(resource.To)):
                    return AssistWords.AlreadyThere(Words.Verbatim(Path.GetFileName(resource.To ?? resource.Path)));
                case "rename" when !Exists(resource.Path):
                case "delete" when !Exists(resource.Path) && !resource.Option("ignoreIfNotExists"):
                    return AssistWords.NotThereTo(Words.Verbatim(Path.GetFileName(resource.Path)), resource.Kind);
                case "create":
                    there[resource.Path] = true;
                    break;
                case "rename" when !(taken && ignored):
                    there[resource.Path] = false;
                    there[resource.To!] = true;
                    if ((Unsaved(editors, resource.Path, "moved") ?? (taken ? Unsaved(editors, resource.To!, "overwritten") : null)) is { } moving)
                    {
                        return moving;
                    }
                    break;
                case "delete":
                    there[resource.Path] = false;
                    if (Unsaved(editors, resource.Path, "deleted") is { } deleting)
                    {
                        return deleting;
                    }
                    break;
            }
        }
        return null;
    }

    /// <summary>Saves the open files with edits under a path a file operation takes: why one could not be, before it
    /// <paramref name="went"/> (moved, overwritten, deleted, as the message selects), else null.</summary>
    private static Words? Unsaved(EditorArea editors, string path, string went)
    {
        foreach (OpenDocument document in editors.Documents.Where(d => d.IsModified && PathNames.Within(d.Path, path)).ToList())
        {
            if (!editors.Save(document))
            {
                return AssistWords.NotSavedBefore(Words.Verbatim(document.Name), went);
            }
        }
        return null;
    }

    /// <summary>Makes a file operation, telling the recording of a file not open it makes, or empties to be written over.</summary>
    private static void Operate(EditorArea editors, Resource resource, CommandHistory.Recording recording)
    {
        bool exists = File.Exists(resource.Path) || Directory.Exists(resource.Path);
        bool closed = editors.Find(resource.Path) is null;
        switch (resource.Kind)
        {
            case "create" when exists && closed && File.Exists(resource.Path) && resource.Option("overwrite"):
                // Emptied in order with the changes before and after it, its text before kept for Undo.
                recording.Change(resource.Path, _ => string.Empty);
                break;
            case "create" when !exists || resource.Option("overwrite"):
            {
                if (closed)
                {
                    recording.Made(resource.Path);
                }
                else
                {
                    recording.Watch(resource.Path);
                }
                FileText.SaveNew(resource.Path, string.Empty);
                editors.Find(resource.Path)?.Reload(overUnsaved: true);
                break;
            }
            case "rename" when resource.To is { } to:
                if ((File.Exists(to) || Directory.Exists(to)) && !PathNames.Same(to, resource.Path))
                {
                    // Ignored, as its options ask: the refusal stopped every other rename onto something there.
                    if (!resource.Option("overwrite") || Directory.Exists(to))
                    {
                        return;
                    }
                    Delete(editors, to, recursive: false, recording);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (recording.Move(resource.Path, to) is { } failed)
                {
                    throw new WorkspaceEditFailed(failed);
                }
                break;
            case "delete" when exists:
                Delete(editors, resource.Path, resource.Option("recursive"), recording);
                break;
        }
    }

    /// <summary>Moves a file or folder to the Trash, as the Explorer's Delete does, closing the open files that went with it
    /// (saved before, <see cref="Refusal"/>): the recording keeps where it went, which its Undo moves back. A folder holding
    /// anything goes only where the edit asks for it <paramref name="recursive"/>ly.</summary>
    internal static void Delete(EditorArea editors, string path, bool recursive, CommandHistory.Recording recording)
    {
        if (!recursive && Directory.Exists(path) && new DirectoryInfo(path).LinkTarget is null && Directory.EnumerateFileSystemEntries(path).Any())
        {
            throw new DiskRefusedException(SystemFailures.FolderNotEmpty(Words.Verbatim(Path.GetFileName(path))));
        }
        recording.Deleted(path, Trash.Move(path));
        foreach (OpenDocument document in editors.Documents.Where(d => PathNames.Within(d.Path, path)).ToList())
        {
            editors.CloseDeleted(document);
        }
    }

    /// <summary>What an edit does to each file, as a refactoring's answer names them: made, moved or deleted, else changed,
    /// with the lines (from one) its edits start on, as the editor counts those of the text it was made for, which
    /// <paramref name="texts"/> gives (<see cref="Answered"/>), so found before it is applied. A file made and then filled is
    /// one made.</summary>
    public static IReadOnlyList<RefactoredFile> Files(JsonElement edit, Func<string, TextSnapshot?> texts)
    {
        List<RefactoredFile> files = [];
        HashSet<string> made = new(StringComparer.Ordinal);
        foreach (FileEdits change in Shapes.WorkspaceEdit(edit))
        {
            if (change.Operation is { } operation)
            {
                Resource resource = Resource.Read(operation);
                RefactoredChange kind = resource.Kind switch { "create" => RefactoredChange.Created, "rename" => RefactoredChange.Moved, _ => RefactoredChange.Deleted };
                if (kind == RefactoredChange.Created)
                {
                    made.Add(resource.Path);
                }
                files.Add(new RefactoredFile(resource.Path, kind, [], resource.To));
                continue;
            }
            string path = DocumentUris.ToPath(change.Uri);
            if (made.Contains(path) || change.Edits.Count == 0)
            {
                continue;
            }
            TextSnapshot? text = texts(path);
            IReadOnlyList<int> lines = [.. change.Edits.Select(e => ServerPlaces.PositionOf(text, e.Range.Start).Line + 1).Distinct().Order()];
            if (files.FindIndex(f => f.Path == path && f.Change == RefactoredChange.Changed) is int at and >= 0)
            {
                files[at] = files[at] with { Lines = [.. files[at].Lines.Concat(lines).Distinct().Order()] };
            }
            else
            {
                files.Add(new RefactoredFile(path, RefactoredChange.Changed, lines));
            }
        }
        return files;
    }

    /// <summary>What an edit does to each file (<see cref="Files"/>), as the open files were as it was asked
    /// (<see cref="Answered"/>), the files not open read off the window's thread.</summary>
    public static async Task<IReadOnlyList<RefactoredFile>> FilesAsync(EditorArea editors, JsonElement edit, Asked? asked)
    {
        Func<string, TextSnapshot?> answered = Answered(editors, asked);
        Dictionary<string, TextSnapshot?> open = new(PathNames.Comparer);
        foreach (string path in Paths(edit).Where(p => editors.Find(p) is not null || asked?.Trackers.Keys.Any(d => d.Path == p) == true))
        {
            open.TryAdd(path, answered(path));
        }
        return await BackgroundWork.Run(() => Files(edit, path => open.TryGetValue(path, out TextSnapshot? text) ? text : ServerPlaces.Read(path)));
    }

    /// <summary>Every file an edit changes, makes, moves (from and to) or deletes.</summary>
    public static IReadOnlyList<string> Paths(JsonElement edit)
    {
        List<string> paths = [];
        foreach (FileEdits change in Shapes.WorkspaceEdit(edit))
        {
            if (change.Operation is not { } operation)
            {
                paths.Add(DocumentUris.ToPath(change.Uri));
                continue;
            }
            Resource resource = Resource.Read(operation);
            paths.Add(resource.Path);
            if (resource.To is { } to)
            {
                paths.Add(to);
            }
        }
        return paths;
    }

    /// <summary>The files and folders an edit's renames move, each where it was.</summary>
    public static IReadOnlyList<string> Moved(JsonElement edit) => [.. Renames(edit).Select(r => r.From)];

    /// <summary>The files and folders an edit's renames move, each where it was and where it goes.</summary>
    public static IReadOnlyList<(string From, string To)> Renames(JsonElement edit) =>
        [.. Shapes.WorkspaceEdit(edit).Where(c => c.Operation is not null).Select(c => Resource.Read(c.Operation!.Value)).Where(r => r.To is not null).Select(r => (r.Path, r.To!))];

    /// <summary>The files an edit's creates make.</summary>
    public static IReadOnlyList<string> Creates(JsonElement edit) =>
        [.. Shapes.WorkspaceEdit(edit).Where(c => c.Operation is not null).Select(c => Resource.Read(c.Operation!.Value)).Where(r => r.Kind == "create").Select(r => r.Path)];

    /// <summary>The files and folders an edit's deletes take.</summary>
    public static IReadOnlyList<string> Deletes(JsonElement edit) =>
        [.. Shapes.WorkspaceEdit(edit).Where(c => c.Operation is not null).Select(c => Resource.Read(c.Operation!.Value)).Where(r => r.Kind == "delete").Select(r => r.Path)];

    /// <summary>Whether an edit changes a range of a file already.</summary>
    public static bool Changes(JsonElement edit, string path, LspRange range) =>
        Shapes.WorkspaceEdit(edit).Any(c => c.Operation is null && c.Edits.Any(e => e.Range == range) && PathNames.Same(DocumentUris.ToPath(c.Uri), path));

    /// <summary>One of an edit's file operations (create, rename or delete): its paths and its options. A rename's new
    /// name is the server's own spelling (<see cref="DocumentUris.ToNewPath"/>), so one changing only letter case moves.</summary>
    [VerbatimWords("a language server's message read wrongly, or Passenger's answer to one, which the server's log and Passenger's name in English")]
    private sealed record Resource(string Kind, string Path, string? To, JsonElement Options)
    {
        public static Resource Read(JsonElement operation)
        {
            string kind = JsonMembers.Text(operation, "kind") ?? string.Empty;
            string path = DocumentUris.ToPath(Named(operation, kind == "rename" ? "oldUri" : "uri"));
            string? to = kind == "rename" ? DocumentUris.ToNewPath(Named(operation, "newUri")) : null;
            return new Resource(kind, path, to, JsonMembers.Value(operation, "options") ?? default);
        }

        public bool Option(string name) => JsonMembers.Bool(Options, name) == true;

        /// <summary>A file an operation cannot go without: missing or of another kind, the edit does not read.</summary>
        private static string Named(JsonElement operation, string name) =>
            JsonMembers.Text(operation, name) ?? throw new JsonException($"A language server's file operation's {name} is missing or no string");
    }
}

/// <summary>What a refactoring came to, for its dialog, the status bar and an agent alike: what to say of it, why it was
/// not made (then nothing changed), each file it changed, the open files it left alone as edited meanwhile, by name, and
/// the uses it could not change, each with why.</summary>
public sealed record RefactorOutcome(Words Said, Words? Problem, IReadOnlyList<RefactoredFile> Files, IReadOnlyList<string> Left)
{
    public IReadOnlyList<UnchangedUse> Unchanged { get; init; } = [];

    /// <summary>Why a file the change takes along could not be moved, the change made all the same; null once each was.</summary>
    public Words? Unmoved { get; init; }

    /// <summary>What a rename went without, which <see cref="Said"/> says too: the uses in a project that did not load; null where none.</summary>
    public Words? Without { get; init; }

    /// <summary>Where the server that made it asked a name it wrote be renamed at once (TypeScript's Extract to function's
    /// new function), in the text as it left it; null where it asked none.</summary>
    public LspLocation? RenameAt { get; init; }

    /// <summary>The place in another file that what the person was in moved to, on the server's lines; null where they stay.</summary>
    public (string Path, LspPosition At)? GoesTo { get; init; }

    /// <summary>For a refusal only for uses it can't see: what a person is asked, naming them, and the change made anyway,
    /// leaving them; null for any other.</summary>
    public FixConfirmed? Anyway { get; init; }

    public static RefactorOutcome Refused(Words problem) => new(problem, problem, [], []);

    /// <summary>The same, saying this too after what it came to, where it changed a file.</summary>
    public RefactorOutcome Telling(Words? more) => more is null || Problem is not null || Files.Count == 0 ? this : this with { Said = Said.IsEmpty ? more : Clauses.Then(Said, more) };
}

/// <summary>A use a refactoring left as it was, which the change leaves wrong: its file, its line and column from one as
/// the editor counts the text as it was, and why.</summary>
public sealed record UnchangedUse(string Path, int Line, int Column, Words Why);

/// <summary>A file a refactoring changed: created, changed, moved (to <paramref name="To"/>) or deleted, with the lines its
/// edits start on, from one, as the editor counts the text as it was.</summary>
public sealed record RefactoredFile(string Path, RefactoredChange Change, IReadOnlyList<int> Lines, string? To = null);

/// <summary>What a refactoring did to a file, which an agent reads as its name in lower case ("moved").</summary>
public enum RefactoredChange
{
    Changed,
    Created,
    Moved,
    Deleted,
}

/// <summary>A file's edits in the server's places, with the text they were found in where Passenger read the file itself (a
/// Godot scene as its project's index holds it), which they fit only while the file is that text
/// (<see cref="WorkspaceEdits.OutOfDateAsync"/>); null for places a language server gave, which its own checks judge.</summary>
public sealed record PlacedEdits(string Path, IReadOnlyList<LspTextEdit> Edits, string? Read = null);

/// <summary>A workspace edit that could not be made, and why: a file it renames onto is there already, one it renames
/// or deletes is not, an open file it moves could not be saved first, or the disk refused. An MCP tool says it as its
/// error, in English; the window in the person's language (<see cref="Why"/>).</summary>
public sealed class WorkspaceEditFailed(Words why) : InvalidOperationException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>The open documents followed from a request's sending until its answer is applied.</summary>
public sealed class Asked(Dictionary<OpenDocument, ChangeTracker> trackers) : IDisposable
{
    public IReadOnlyDictionary<OpenDocument, ChangeTracker> Trackers => trackers;

    /// <summary>When the request was about to be sent: a file not open written after it, or a moment before, may be one
    /// the server answered for as it was (<see cref="WorkspaceEdits.StaleAsync"/>).</summary>
    public DateTime Since { get; } = DateTime.UtcNow;

    /// <summary>The same moment as a timestamp of Stopwatch's, to measure the IDE's own moments from.</summary>
    public long Sent { get; } = Stopwatch.GetTimestamp();

    public void Dispose()
    {
        foreach (ChangeTracker tracker in trackers.Values)
        {
            tracker.Dispose();
        }
    }
}

/// <summary>A command that applies a language server's edit across files, a person's or an agent's, made a moment after
/// a file not open was written (by Undo, a refactoring, an agent, a checkout): refused by
/// <see cref="WorkspaceEdits.StaleAsync"/> for files the server may not have read as they are on disk, it is worked out
/// again once the server holds each as the disk has it, for up to <see cref="Limit"/> in all, saying what it waits for. A
/// file seen so is trusted until it is written again; one written once the server was asked is refused at once.</summary>
public sealed class Patience
{
    /// <summary>How long a command waits for the server, in all, before it refuses: longer on a slower machine
    /// (<see cref="Waits"/>), as the server it waits on is slower there too.</summary>
    public static TimeSpan Limit => Waits.Of(TimeSpan.FromSeconds(10));

    private readonly Deadline until = Deadline.In(Limit);
    private readonly Dictionary<string, (FileStamp Stamp, string Hash)> seen = new(StringComparer.Ordinal);
    private readonly List<string> behind = [];
    private readonly HashSet<string> awaited = new(StringComparer.Ordinal);
    private readonly Action<Words?> waiting;
    private readonly Action<Words?> stages;
    private readonly Func<RoslynSession?> session;
    private Held? held;

    private Patience(Action<Words?> waiting, Action<Words?> stages, Func<RoslynSession?> session)
    {
        this.waiting = waiting;
        this.stages = stages;
        this.session = session;
    }

    /// <summary>Says a stage of the command's own work as it goes (a project's XAML read for it), null once it is past.</summary>
    public void Say(Words? stage) => stages(stage);

    /// <summary>The attempt's answer, the attempt made again each time it threw for files the server had yet to read, once
    /// it has read them, <paramref name="waiting"/> told what it waits for meanwhile and null once it waits no more. Each
    /// attempt waits first for the writes of files not open asked for before it (<paramref name="writes"/>' Undo, another
    /// change), so its server is asked of the files as they leave them, and lets go of the files heard changed that the C#
    /// <paramref name="server"/> running then holds as the disk has them (<see cref="WorkspaceEdits.SettleAsync"/>).</summary>
    public static Task<T> RunAsync<T>(CommandHistory writes, Func<RoslynSession?> server, Func<Patience, Task<T>> attempt, Action<Words?> waiting,
        CancellationToken cancel) =>
        RunAsync(writes, server, attempt, _ => false, waiting, cancel);

    /// <summary>As <see cref="RunAsync{T}(CommandHistory, Func{RoslynSession?}, Func{Patience, Task{T}}, Action{Words?}, CancellationToken)"/>,
    /// the attempt also made again when its answer is one it <paramref name="refused"/> for such files. An attempt changes
    /// nothing before its edit is found fit, so another is as the first; its refusal once the time is spent says what it
    /// waited for. The command's own stages go to <paramref name="stages"/> where given, else to <paramref name="waiting"/>.</summary>
    public static async Task<T> RunAsync<T>(CommandHistory writes, Func<RoslynSession?> server, Func<Patience, Task<T>> attempt, Func<T, bool> refused,
        Action<Words?> waiting, CancellationToken cancel, Action<Words?>? stages = null)
    {
        Patience patience = new(waiting, stages ?? waiting, server);
        try
        {
            while (true)
            {
                if (writes.WritingNow is { } other)
                {
                    patience.awaited.UnionWith(writes.PathsWriting());
                    waiting(AssistWords.WaitingForWrites(other));
                    await writes.WrittenAsync().WaitAsync(cancel);
                    waiting(null);
                }
                if (server() is { } session)
                {
                    await WorkspaceEdits.SettleAsync(session, cancel);
                }
                patience.behind.Clear();
                try
                {
                    T answer = await attempt(patience);
                    if (patience.behind.Count == 0 || !refused(answer))
                    {
                        return answer;
                    }
                }
                catch (InvalidOperationException) when (patience.behind.Count > 0)
                {
                    // Refused for the files behind, which the server reads in a moment.
                }
                await patience.CatchUpAsync(cancel);
            }
        }
        finally
        {
            waiting(null);
        }
    }

    /// <summary>The files not open written for the command to wait for before it was asked (an Undo's), which its server is to
    /// have read as they are on disk whether its edit changes them or not.</summary>
    internal IReadOnlyCollection<string> Awaited => awaited;

    /// <summary>Whether the server was seen holding a file as the disk has it, unwritten since: what it works out now is
    /// from that text, so the moment after the write is past.</summary>
    internal bool Trusts(string path) => seen.TryGetValue(path, out (FileStamp Stamp, string Hash) was) && was.Stamp == FileStamp.Of(path);

    /// <summary>Whether the server holds a file trusted as the text it was seen as; one not trusted is judged by its time.</summary>
    internal bool AsSeen(string path, string hash) => !Trusts(path) || seen[path].Hash == hash;

    /// <summary>The words an attempt is refused in for files the server may not have read as they are: while time is left
    /// <paramref name="said"/>, the files waited for before the next attempt; after it <paramref name="kept"/>.</summary>
    internal Words Behind(IReadOnlyList<string> paths, Held? server, Words said, Words kept)
    {
        if (until.Passed)
        {
            IdeLog.Write(IdeLog.Ide, $"Waited {Durations.Said(Limit)} for the language server to read {Told(paths, session()?.Server.WatchedFiles)}");
            return kept;
        }
        behind.AddRange(paths);
        held = server;
        return said;
    }

    /// <summary>Each file, when it was written and when the server was told it changed (<see cref="WatchedFiles.ToldAt"/>),
    /// for the log: a server told late, or never, had no word of the file to read it by.</summary>
    internal static string Told(IEnumerable<string> paths, WatchedFiles? watched)
    {
        DateTime now = DateTime.UtcNow;
        long stamp = Stopwatch.GetTimestamp();
        return string.Join("; ", paths.Select(p => $"{Path.GetFileName(p)}, {(File.Exists(p) ? $"written {Durations.Said(now - File.GetLastWriteTimeUtc(p))} before" : "deleted")}, "
            + (watched?.ToldAt(p) is { } at ? $"its change told the server {Durations.Said(Stopwatch.GetElapsedTime(at, stamp))} before" : "no change of it told the server since it started")));
    }

    /// <summary>Waits until the server holds each file behind as the disk has it, unwritten while it was read, and none
    /// gone from the disk; where the server cannot say (no Passenger extension, no document of that path), until the moment
    /// after its write has passed.</summary>
    private async Task CatchUpAsync(CancellationToken cancel)
    {
        HashSet<string> untold = new(StringComparer.Ordinal);
        HashSet<string> dropped = new(StringComparer.Ordinal);
        if (!until.Passed)
        {
            string first = behind[0];
            waiting(File.Exists(first) ? AssistWords.WaitingToReadAsOnDisk(Words.Verbatim(Path.GetFileName(first)))
                : AssistWords.WaitingToLetGo(Words.Verbatim(Path.GetFileName(first))));
        }
        while (!until.Passed)
        {
            List<string> asking = [.. behind.Where(p => !Trusts(p) && !untold.Contains(p) && !dropped.Contains(p))];
            if (held is not null && asking.Count > 0)
            {
                try
                {
                    IReadOnlyList<Roslyn.Extension.TextHeld> texts = await held(asking);
                    foreach (Roslyn.Extension.TextHeld none in texts.Where(t => t.Hash is null))
                    {
                        (File.Exists(none.Path) ? untold : dropped).Add(none.Path);
                    }
                    // Each file read off the window's thread, as files of any size may be waited for.
                    foreach ((string path, FileStamp stamp, string hash) in await BackgroundWork.Run(() => HeldAsOnDisk(texts)))
                    {
                        seen[path] = (stamp, hash);
                    }
                }
                catch (LanguageServerFailed)
                {
                    held = null;
                }
            }
            DateTime past = DateTime.UtcNow - WorkspaceEdits.Catching;
            if (behind.All(p => File.Exists(p) ? Trusts(p) || ((held is null || untold.Contains(p)) && File.GetLastWriteTimeUtc(p) <= past) : held is null || dropped.Contains(p)))
            {
                return;
            }
            await Task.Delay(100, cancel);
        }
    }

    /// <summary>The files the server holds as the disk has them, unwritten while they were read, each with its stamp and the
    /// fingerprint of the text held.</summary>
    private static List<(string Path, FileStamp Stamp, string Hash)> HeldAsOnDisk(IReadOnlyList<Roslyn.Extension.TextHeld> texts)
    {
        List<(string Path, FileStamp Stamp, string Hash)> unwritten = [];
        foreach (Roslyn.Extension.TextHeld text in texts)
        {
            if (FileStamp.Of(text.Path) is { } stamp && text.Hash is { } hash && HeldTexts.OnDisk(text.Path, hash) == true && FileStamp.Of(text.Path) == stamp)
            {
                unwritten.Add((text.Path, stamp, hash));
            }
        }
        return unwritten;
    }
}
