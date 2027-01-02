using System.Diagnostics;
using System.Runtime.CompilerServices;
using Passenger.App.History;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>Undo of a command that changed more than one file, moved, made one or changed more than files (a
/// <see cref="Part"/>), as a rename or Write to Launch Profile does: Undo where it is the last change (the Solution view,
/// or an editor whose file holds nothing of its own newer) takes all of it back at once, the files it moved going back,
/// every file's text as it was and the files it made or copied gone, and Redo makes all of it again, each only while
/// every file is still as the command left it. One that changed one open file's text alone is that file's own undo step;
/// one file not open, with no undo of its own, is one. The files not open are read and written off the window's thread,
/// every write of them (a command's, Replace in Files', Undo's and Redo's) in one order (<see cref="InTurnAsync"/>).</summary>
public sealed class CommandHistory
{
    /// <summary>The most commands kept, the oldest going first.</summary>
    public const int Limit = 10;

    /// <summary>The id the window's work of writing files not open is told under, saying which are left.</summary>
    public const string WritingFiles = "edit.writeFiles";

    private readonly EditorArea editors;
    private readonly List<Command> done = [];
    private readonly List<Command> undone = [];
    /// <summary>The commands being made, from their recording's start until it is disposed.</summary>
    private readonly List<Recording> making = [];
    /// <summary>The writes of files not open asked for and not yet ended, in their order.</summary>
    private readonly List<Turn> turns = [];
    /// <summary>Done once every write of files not open asked for so far has ended; it never faults.</summary>
    private Task written = Task.CompletedTask;
    private Working? writing;
    private (Task Until, TaskCompletionSource Reached)? holdNext;
    /// <summary>The last look at a command's files not open, for taking it back or making it again (true), by path, with how
    /// many puts had begun as it looked: a later look of the same reads only a file whose length or write time moved.</summary>
    private (Command Command, bool Redo, Dictionary<string, Look> Files, int Puts)? looked;
    /// <summary>The command an Undo or Redo is putting, until its files not open are written and it has ended.</summary>
    private (Command Command, Task Ended)? putting;
    private int puts;
    /// <summary>Whether the history let go of the command being put meanwhile, which it then does once that ends.</summary>
    private bool putDropped;

    internal CommandHistory(EditorArea editors)
    {
        this.editors = editors;
        editors.Closed += (_, _) => LetGoOfClosed([.. done, .. undone, .. putting is var (put, _) ? [put] : Array.Empty<Command>()]);
    }

    /// <summary>Commands' texts let go of the files closed since, which are put by their paths from then on.</summary>
    private void LetGoOfClosed(IEnumerable<Command> commands)
    {
        foreach (TextChange text in commands.SelectMany(c => c.Texts).Where(t => t.Document is not null && !IsOpen(t.Document)))
        {
            text.LetGo();
        }
    }

    /// <summary>Follows what a command changes from now until the recording is disposed: the open files' text, the files
    /// not open it is told it writes or makes (<see cref="Recording.Watch"/>, or with their texts <see cref="Recording.Wrote"/>)
    /// and the files it moves (<see cref="Recording.Move"/>). Kept as a command of its own when it changed more than one
    /// file or one not open, moved one or made one.</summary>
    public Recording Record(Words name) => new(this, editors, name, ownWrites: false);

    /// <summary>A command that waits between its writes (a project's read, a program it runs), followed as <see cref="Record"/>
    /// follows one but taking of the open files only those it writes (<see cref="Recording.Watch"/>), each as it wrote it:
    /// what the person types meanwhile, in any file, stays the person's own.</summary>
    public Recording RecordWrites(Words name) => new(this, editors, name, ownWrites: true);

    /// <summary>Where the writes of files not open are told as the window's work (<see cref="WritingFiles"/>); null tells
    /// none.</summary>
    public ActionWork? Work { get; set; }

    /// <summary>Lets go of the folders an Undo or Redo moves, told whether it is a Redo, until disposed: what builds in them or
    /// watches inside them, which would keep a folder from moving or make it again where it was, done once they may move;
    /// null lets go of nothing.</summary>
    public Func<IReadOnlyList<string>, bool, Task<IDisposable>>? LetGo { get; set; }

    /// <summary>Where a command keeps the bytes of files that hold no text (<see cref="LandedFiles"/>), a folder of its own, and the
    /// part of the command that puts them back from there; null where no window keeps any.</summary>
    public (Func<string> Folder, Func<LandedFiles, string, Words, Part> Part)? KeepsBytes { get; set; }

    /// <summary>The command being made that Undo or Redo there waits for: in a file's editor, one whose change is what that
    /// file's next undo step would take; in the Solution view (no file), the first being made that has changed anything.</summary>
    public Recording? Making(OpenDocument? document) => making.FirstOrDefault(r => r.Changed(document));

    /// <summary>The command being made that Undo or Redo in a file's editor waits for where it would reach the latest command
    /// over the file's own steps (<see cref="Reaching"/>): its file's own, else the first that has changed anything, begun
    /// since the file's own last step moved.</summary>
    public Recording? MakingOver(OpenDocument document) => Making(document)
        ?? making.FirstOrDefault(r => r.Changed(null) && !(TextDocument.MovedAt(document.Text.NextUndo) > r.Started));

    /// <summary>Whether a command is being made, its recording not yet ended, or taken back or made again.</summary>
    public bool IsMaking => making.Count > 0 || putting is not null;

    /// <summary>A command's recording ended, kept or not, or an Undo or Redo of one did.</summary>
    public event EventHandler? Ended;

    /// <summary>Whether a write of a file not open is asked for or under way and has yet to end.</summary>
    public bool IsWriting(string path) => turns.Any(t => !t.Ended && t.Paths.Contains(path));

    /// <summary>The files not open the writes asked for or under way write.</summary>
    public IReadOnlyList<string> PathsWriting() => [.. turns.Where(t => !t.Ended).SelectMany(t => t.Paths)];

    /// <summary>What writes files not open now, as its work says it ("Undo Rename Foo to Bar"); null when nothing does.</summary>
    public Words? WritingNow => turns.FirstOrDefault(t => !t.Ended)?.What;

    /// <summary>The change under way that would be left half made were it cut off now, by its name: one being made that has changed something, or
    /// taken back or made again; null for none.</summary>
    public Words? UnderWay => WritingNow ?? Making(null)?.Name ?? putting?.Command.Name;

    /// <summary>Done once no change is (<see cref="UnderWay"/>).</summary>
    public async Task RestedAsync()
    {
        while (UnderWay is not null)
        {
            await (Making(null)?.Ended ?? putting?.Ended ?? written);
        }
    }

    /// <summary>Done once every write of files not open asked for so far has ended, whether or not it was refused.</summary>
    public Task WrittenAsync() => written;

    /// <summary>The next write of files not open waits until <paramref name="until"/> has ended before it begins, as a slow
    /// disk keeps it, for a test of what goes on meanwhile: done once that write is waiting.</summary>
    public Task HoldNextWrite(Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        holdNext = (until, reached);
        return reached.Task;
    }

    /// <summary>Writes files not open off the window's thread once every write asked for before it has ended, the window's
    /// work saying which of <paramref name="paths"/> are left under <paramref name="what"/> until it ends; the write is
    /// told of each file it has written, from its own thread. What it answers.</summary>
    internal Task<T> InTurnAsync<T>(Words what, IReadOnlyCollection<string> paths, Func<Action<string>, T> write)
    {
        UiThread.Check();
        Turn turn = new(what, new HashSet<string>(paths, PathNames.Comparer), [.. paths]);
        turns.Add(turn);
        Say();
        Task before = written;
        (Task Until, TaskCompletionSource Reached)? hold = holdNext;
        holdNext = null;
        Task<T> work = BackgroundWork.Run(async () =>
        {
            await before;
            if (hold is { } held)
            {
                held.Reached.TrySetResult();
                await held.Until;
            }
            return write(path => UiThread.Post(() => Wrote(turn, path)));
        });
        turn.Work = work;
        written = work.Ended();
        return EndedAsync(work, turn);
    }

    private async Task<T> EndedAsync<T>(Task<T> work, Turn turn)
    {
        try
        {
            return await work;
        }
        finally
        {
            turns.Remove(turn);
            Say();
        }
    }

    private void Wrote(Turn turn, string path)
    {
        if (turn.Left.Remove(path) && turns.Contains(turn))
        {
            Say();
        }
    }

    /// <summary>The window's work while files not open are written: the first write under way and the files it has left.</summary>
    private void Say()
    {
        if (turns.Count == 0)
        {
            // Its words go with it: what the change says once written is said after.
            writing?.Say(string.Empty);
            writing?.Dispose();
            writing = null;
            return;
        }
        Turn first = turns[0];
        List<string> left = [.. first.Left.Select(Path.GetFileName).OfType<string>()];
        Words files = Words.Verbatim(string.Join(", ", left.Take(3)));
        Words stage = left.Count == 0 ? EditorWords.Writing(first.What)
            : left.Count > 3 ? EditorWords.WritingFilesAndMore(first.What, files, left.Count - 3) : EditorWords.WritingFiles(first.What, files);
        if (writing is null)
        {
            writing = Work?.Begin(WritingFiles, stage, stoppable: false);
        }
        else if (writing.Stage != stage)
        {
            writing.Say(stage);
        }
    }

    /// <summary>A write of files not open asked for: what it is, the files it writes, those it has yet to, and the work
    /// writing them, ended once its last write has (before the window has heard).</summary>
    private sealed class Turn(Words what, HashSet<string> paths, List<string> left)
    {
        public Words What { get; } = what;

        public HashSet<string> Paths { get; } = paths;

        public List<string> Left { get; } = left;

        public Task? Work { get; set; }

        public bool Ended => Work?.IsCompleted == true;
    }

    /// <summary>The command Undo takes back there: in a file's editor, the one whose change is that file's next undo
    /// step; in the Solution view (no file), the latest. Null when Undo is the file's own.</summary>
    public Command? ToUndo(OpenDocument? document) => Find(done, document, redo: false);

    /// <summary>The command Redo makes again there, as <see cref="ToUndo"/> finds it.</summary>
    public Command? ToRedo(OpenDocument? document) => Find(undone, document, redo: true);

    /// <summary>The command Undo (Redo, given true) takes back in a file's editor that asks before it does: the latest
    /// (<see cref="Latest"/>), where nothing the window holds keeps it from being put (<see cref="HeldBack"/>), else the one
    /// whose change is the file's next step (<see cref="ToUndo"/>); null where Undo there is the file's own.</summary>
    public Command? Reaching(OpenDocument document, bool redo) =>
        Latest(document, redo) is { } latest && HeldBack(latest, redo) is null ? latest : redo ? ToRedo(document) : ToUndo(document);

    /// <summary>The latest command (taken back, given true) a file's editor reaches over its own steps: none of the file's
    /// own has moved its way since the command did (<see cref="TextDocument.MovedAt"/>), and the command changed that file,
    /// or no put of it from an editor of a file it left was refused (<see cref="Command.PassedOver"/>) nor declined in this
    /// one (<see cref="Command.DeclinedIn"/>); null where none is.</summary>
    public Command? Latest(OpenDocument document, bool redo)
    {
        if ((redo ? undone : done) is not [.., Command latest])
        {
            return null;
        }
        bool newer = TextDocument.MovedAt(redo ? document.Text.NextRedo : document.Text.NextUndo) > latest.At;
        bool passed = !latest.Texts.Any(t => t.Document == document) && (latest.PassedOver is not null || latest.DeclinedIn(document));
        return newer || passed ? null : latest;
    }

    /// <summary>Why what the window holds keeps a command from being taken back (or made again) now, as
    /// <see cref="BlockedAsync"/> first asks it, none of its files read: null where nothing does.</summary>
    public Words? HeldBack(Command command, bool redo) => Blocked(command, redo, null);

    /// <summary>Notes that a put of a command from an editor of a file it left was refused, with why, so those editors' Undo
    /// and Redo go on to their own steps until it is put from elsewhere.</summary>
    public static void PassOver(Command command, Words why) => command.PassedOver = why;

    /// <summary>Notes that the person declined a command's Undo or Redo in an editor of a file it left, so that editor's Undo
    /// and Redo take its file's own steps over it until it is put from elsewhere or a newer command comes.</summary>
    public static void Decline(Command command, OpenDocument document) => command.Decline(document);

    /// <summary>Forgets every command, as a folder closing does.</summary>
    public void Clear()
    {
        looked = null;
        Drop(done);
        Drop(undone);
    }

    /// <summary>Why a command cannot be taken back (or made again) now, naming the first file changed or moved since, or
    /// saying the history has let it go; null when it can. What its parts read of the disk at length (<see cref="Part.Read"/>)
    /// and its files not open are looked at off the window's thread, a file read only when its length or last write time
    /// moved since the last look at it; an Undo or Redo under way, and the writes asked for of its files, are waited out
    /// first.</summary>
    public async Task<Words?> BlockedAsync(Command command, bool redo)
    {
        while (true)
        {
            if (putting is { } other)
            {
                await other.Ended;
            }
            else if (Closed(command, redo).Any(f => IsWriting(f.Path)))
            {
                await written;
            }
            else
            {
                break;
            }
        }
        foreach (Part part in command.Parts)
        {
            if (part.Read is { } read && await read(redo) is { } changed)
            {
                return changed;
            }
        }
        // What goes to the Trash (a deletion made again, a copy taken back) goes only while it is as it was last left.
        if ((redo ? command.Deleted : command.Copied).Where(t => t.Left is not null).ToList() is { Count: > 0 } leaving
            && await BackgroundWork.Run(() => leaving.Select(t => MadeFolders.Unlike(t.Path, t.Left!)).FirstOrDefault(u => u is not null)) is { } since)
        {
            return since;
        }
        if (Blocked(command, redo, null) is { } blocked)
        {
            return blocked;
        }
        int begun = puts;
        List<(string Path, TextSnapshot Text, bool Made)> files = Closed(command, redo);
        Dictionary<string, Look>? earlier = looked is { } last && last.Command == command && last.Redo == redo ? last.Files : null;
        (Words? unlike, Dictionary<string, Look> looks) = files.Count == 0 ? (null, []) : await BackgroundWork.Run(() => LookAt(files, earlier));
        looked = unlike is null ? (command, redo, looks, begun) : null;
        return unlike ?? Blocked(command, redo, looks);
    }

    /// <summary>Takes a command back (or makes it again, given true), the folders it moves let go of (<see cref="LetGo"/>),
    /// asked again as <see cref="BlockedAsync"/> asks and at once after, so nothing comes between the look and the change:
    /// its moves (within <paramref name="moving"/>) and the open files' steps on the window's thread, its files not open
    /// written off it in order as the look found them stored. Why not, null once done, one refused partway having taken
    /// back what it did, to be asked again; and whether it began, false when refused before it changed anything.</summary>
    public async Task<(Words? Why, bool Began)> PutAsync(Command command, bool redo, Func<Func<Words?>, Words?> moving)
    {
        // Its open files too, whose saves would go over what another program holds.
        if (await editors.ClearAsync([.. command.Texts.Select(t => t.Path), .. Writes(command, redo)]) is { } held)
        {
            return (held, false);
        }
        // Before the look, as letting go may wait; held until the put, or its taking back, has ended.
        using IDisposable? letGo = LetGo is { } letting && Moving(command, redo) is { Count: > 0 } folders ? await letting(folders, redo) : null;
        Dictionary<string, Look> looks;
        while (true)
        {
            if (await BlockedAsync(command, redo) is { } changed)
            {
                return (changed, false);
            }
            // Another put begun since the look, or a write of its files asked for since, may have written what it found.
            if (putting is null && looked is { } look && look.Command == command && look.Redo == redo && look.Puts == puts
                && !Closed(command, redo).Any(f => IsWriting(f.Path)))
            {
                looks = look.Files;
                break;
            }
        }
        if (Blocked(command, redo, looks) is { } since)
        {
            return (since, false);
        }
        looked = null;
        List<Command> from = redo ? undone : done;
        List<Command> to = redo ? done : undone;
        int at = from.IndexOf(command);
        from.RemoveAt(at);
        to.Add(command);
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        putting = (command, ended.Task);
        puts++;
        long began = Stopwatch.GetTimestamp();
        try
        {
            Words? failed = redo ? await RedoAsync(command, looks, moving) : await UndoAsync(command, looks, moving);
            if (failed is not null && to.Remove(command))
            {
                from.Insert(Math.Min(at, from.Count), command);
            }
            else if (failed is null)
            {
                command.At = began;
                command.PassedOver = null;
                command.ClearDeclines();
            }
            return (failed, true);
        }
        finally
        {
            putting = null;
            ended.SetResult();
            Ended?.Invoke(this, EventArgs.Empty);
            if (putDropped)
            {
                putDropped = false;
                Dropped(command);
            }
        }
    }

    /// <summary>The files not open that taking a command back (or making it again, given true) writes, whose saves may
    /// still be landing once it returns (<see cref="EditorArea.LandedAsync(IEnumerable{string}, Action{Words}?)"/>).</summary>
    public IReadOnlyList<string> Writes(Command command, bool redo) =>
    [
        .. command.Texts.Where(t => !IsOpen(t.Document)).Select(t => t.Path),
        .. redo ? command.Created.Select(c => c.Path).Concat(command.Copied.Select(c => c.Path)) : command.Deleted.Select(d => d.Path),
    ];

    /// <summary>The folders taking a command back (or making it again, given true) moves, each where it is and where it goes,
    /// as a refused put moves it back: those of its moves there now, what it deleted or copied, which goes to or from the
    /// Trash, and its parts' (<see cref="Part.Folder"/>).</summary>
    private static List<string> Moving(Command command, bool redo) =>
    [
        .. command.Moves.Select(m => redo ? m : (From: m.To, To: m.From)).Where(m => Directory.Exists(m.From)).SelectMany(m => new[] { m.From, m.To }),
        .. command.Deleted.Concat(command.Copied).Select(t => PathNames.Canonical(t.Path)),
        .. command.Parts.Select(p => p.Folder).OfType<string>().Select(PathNames.Canonical),
    ];

    /// <summary>Why a command cannot be taken back (or made again) now, from what the window holds and where its files are:
    /// its files not open as <paramref name="looks"/> found them, one not looked at counting as changed; with no look, no
    /// file's text is compared, the open files' undo steps alone asked of.</summary>
    private Words? Blocked(Command command, bool redo, IReadOnlyDictionary<string, Look>? looks) =>
        (redo ? undone : done).Contains(command) ? Changed(command, redo, looks, command.Parts) : EditorWords.TakenItsPlace;

    /// <summary>Why a command's files, moves and given parts are no longer as taking it back (or making it again, given true)
    /// needs them, as <see cref="Blocked"/> asks; null when they are.</summary>
    private Words? Changed(Command command, bool redo, IReadOnlyDictionary<string, Look>? looks, IEnumerable<Part> parts)
    {
        foreach ((string from, string to) in command.Moves)
        {
            (string there, string free) = redo ? (from, to) : (to, from);
            if (!Exists(there))
            {
                return EditorWords.NoLongerThere(Path.GetFileName(there));
            }
            // A file the command deleted to take its place is deleted again first, and one it copied there goes first.
            if (Exists(free) && !PathNames.Same(free, there) && !(redo ? command.Deleted : command.Copied).Any(t => PathNames.Same(t.Path, free)))
            {
                return EditorWords.AlreadyThere(Path.GetFileName(free));
            }
        }
        // What goes to the Trash: a deletion made again, a copy taken back.
        foreach (Trashing going in redo ? command.Deleted : command.Copied)
        {
            if (!Exists(going.Path))
            {
                return EditorWords.NoLongerThere(Path.GetFileName(going.Path));
            }
            if (editors.Documents.FirstOrDefault(d => d.IsModified && PathNames.Within(d.Path, going.Path)) is { } edited)
            {
                return EditorWords.EditsNotSaved(edited.Name);
            }
        }
        foreach (Trashing coming in redo ? command.Copied : command.Deleted)
        {
            string name = Path.GetFileName(coming.Path);
            if (coming.Went is not { } went)
            {
                return EditorWords.DeletedOutright(name);
            }
            if (Exists(coming.Path) && !FreedFirst(command, coming.Path, redo))
            {
                return EditorWords.AlreadyThere(name);
            }
            if (!Trash.Holds(went))
            {
                return EditorWords.NoLongerInTrash(name);
            }
        }
        foreach (Creation made in command.Created)
        {
            if (redo)
            {
                if (Exists(made.Path))
                {
                    return EditorWords.AlreadyThere(Path.GetFileName(made.Path));
                }
                continue;
            }
            bool unlike = looks is not null && (editors.Find(made.Path) is { } open
                ? open.Text.Snapshot.ToString() != made.Text.ToString()
                : !looks.ContainsKey(made.Path));
            if (unlike)
            {
                return EditorWords.ChangedSince(Path.GetFileName(made.Path));
            }
        }
        foreach (TextChange text in command.Texts)
        {
            if (IsOpen(text.Document))
            {
                if ((redo ? text.Document!.Text.NextRedo : text.Document!.Text.NextUndo) != text.Step)
                {
                    return EditorWords.ChangedSince(text.Document.Name);
                }
                continue;
            }
            string at = redo ? text.Path : command.Moved(text.Path);
            // Opened since: its tab would keep the edits over what this writes.
            if (editors.Find(at) is { IsModified: true } edited)
            {
                return EditorWords.EditsNotSaved(edited.Name);
            }
            if (looks is not null && !looks.ContainsKey(at))
            {
                return EditorWords.ChangedSince(Path.GetFileName(at));
            }
        }
        foreach (Part part in parts)
        {
            if (part.Blocked(redo) is { } changed)
            {
                return changed;
            }
        }
        return null;
    }

    /// <summary>Whether taking a command back (or making it again, given true) frees a place before what it brings back from
    /// the Trash comes there: taken back, a move's end, a copy and what a part put there go first; made again, a move's start
    /// and a deletion.</summary>
    private static bool FreedFirst(Command command, string path, bool redo) => redo
        ? command.Deleted.Any(d => PathNames.Same(d.Path, path)) || command.Moves.Any(m => PathNames.Same(m.From, path))
        : command.Copied.Any(c => PathNames.Same(c.Path, path)) || command.Moves.Any(m => PathNames.Same(m.To, path))
            || command.Deleted.Any(d => d.InTheWay && PathNames.Same(d.Path, path));

    /// <summary>A command's parts that go first put, taking it back or making it again, and the way back from them begun
    /// (<paramref name="redo"/> saying which): why not, where one is refused, or where what it puts changed while they were
    /// put, then taken back (<see cref="ChangedSinceFirstAsync"/>).</summary>
    private async Task<(Words? Refused, List<Func<Task<Words?>>> Done)> FirstPutAsync(Command command, bool redo, IReadOnlyDictionary<string, Look> looks)
    {
        (Words? unput, bool waited) = await PutFirstAsync(command, redo);
        if (unput is not null)
        {
            return (unput, []);
        }
        List<Func<Task<Words?>>> done = [() => UnputAsync(FirstParts(command, redo), redo)];
        return waited && await ChangedSinceFirstAsync(command, redo, looks) is { } since ? (await TakenBackAsync(since, done), done) : (null, done);
    }

    /// <summary>Why the rest of a command cannot be put once its parts that go first are, where one let the window go on
    /// while it was put (a folder carried off the window's thread): its files not open looked at again off it, then what
    /// the window holds, so nothing comes between that look and the rest of the put; null when nothing it puts changed.</summary>
    private async Task<Words?> ChangedSinceFirstAsync(Command command, bool redo, IReadOnlyDictionary<string, Look> looks)
    {
        List<(string Path, TextSnapshot Text, bool Made)> files = Closed(command, redo);
        if (files.Count > 0 && (await BackgroundWork.Run(() => LookAt(files, looks))).Unlike is { } unlike)
        {
            return unlike;
        }
        return Changed(command, redo, looks, command.Parts.Where(p => !p.First));
    }

    /// <summary>Takes a command back: its parts put first (<see cref="Part.First"/>), what it copied goes to the Trash,
    /// the files it moved go back, the open files take their undo steps and what it deleted comes out of the Trash,
    /// then the files not open are written as they were, off the window's thread, the files it made go and its other
    /// parts are put. Null once done, else why not, what it had done by then taken back
    /// (<see cref="TakenBackAsync"/>).</summary>
    private async Task<Words?> UndoAsync(Command command, IReadOnlyDictionary<string, Look> looks, Func<Func<Words?>, Words?> moving)
    {
        (Words? unput, List<Func<Task<Words?>>> done) = await FirstPutAsync(command, redo: false, looks);
        if (unput is not null)
        {
            return unput;
        }
        List<FilePut> writes = [.. command.Texts.Where(t => !IsOpen(t.Document)).Select(t => Text(t.Path, t.Before, t.After, looks[command.Moved(t.Path)].Stored))];
        // Before the moves go back, so a place a copy took is free.
        foreach (Trashing copied in command.Copied.Reverse())
        {
            if (await ToTrashAsync(copied) is { } kept)
            {
                return await TakenBackAsync(kept, done);
            }
            done.Add(() => FromTrashAsync(copied));
        }
        Words? unmoved = moving(() =>
        {
            foreach ((string from, string to) in command.Moves.Reverse())
            {
                if (editors.MoveFile(to, from) is { } failed)
                {
                    return failed;
                }
                done.Add(() => Task.FromResult(moving(() => editors.MoveFile(from, to))));
            }
            LandedFiles.TakeAwayEmpty(command.MadeOver);
            Step(command, redo: false);
            done.Add(() => Task.FromResult(Restep(command, redo: true)));
            return null;
        });
        if (unmoved is not null)
        {
            return await TakenBackAsync(unmoved, done);
        }
        // Once the moves are back, so one the command moved another over is free.
        foreach (Trashing deleted in command.Deleted.Reverse())
        {
            if (await FromTrashAsync(deleted) is { } untrashed)
            {
                return await TakenBackAsync(untrashed, done);
            }
            done.Add(() => ToTrashAsync(deleted));
        }
        Words what = EditorWords.UndoNamed(command.Name);
        if (await PutFilesAsync(what, writes, done) is { } unwritten)
        {
            return await TakenBackAsync(unwritten, done);
        }
        foreach (Creation made in command.Created)
        {
            made.Stored = editors.Find(made.Path) is { } open ? StoredAs(open) : looks.GetValueOrDefault(made.Path)?.Stored ?? made.Stored;
            if (Unmake(made) is { } failed)
            {
                return await TakenBackAsync(failed, done);
            }
            done.Add(() => InTurnAsync(what, [made.Path], _ => Saved(made.Path, made.Text, made.Stored)));
        }
        foreach (Part part in command.Parts.Reverse().Where(p => !p.First))
        {
            if (await part.Put(false) is { } refused)
            {
                return await TakenBackAsync(refused, done);
            }
            done.Add(() => part.Put(true));
        }
        foreach (Trashing deleted in command.Deleted)
        {
            deleted.Left = await BackgroundWork.Run(() => MadeFolders.Stamps(deleted.Path));
        }
        return null;
    }

    /// <summary>Makes a command again: its parts put first (<see cref="Part.First"/>), the open files take their redo
    /// steps and what it deleted goes to the Trash, the files it made and the files not open are written as it left
    /// them, off the window's thread, then the files it moved move again, what it copied comes out of the Trash and its
    /// other parts are put. Null once done, else why not, what it had done by then taken back
    /// (<see cref="TakenBackAsync"/>).</summary>
    private async Task<Words?> RedoAsync(Command command, IReadOnlyDictionary<string, Look> looks, Func<Func<Words?>, Words?> moving)
    {
        List<Func<Task<Words?>>> cleared = [];
        if (await DeletedAgainAsync(command, inTheWay: true, cleared) is { } stays)
        {
            return await TakenBackAsync(stays, cleared);
        }
        (Words? unput, List<Func<Task<Words?>>> done) = await FirstPutAsync(command, redo: true, looks);
        if (unput is not null)
        {
            return await TakenBackAsync(unput, cleared);
        }
        done.InsertRange(0, cleared);
        List<FilePut> writes =
        [
            .. command.Created.Select(c => Text(c.Path, c.Text, null, c.Stored)),
            .. command.Texts.Where(t => !IsOpen(t.Document)).Select(t => Text(t.Path, t.After, t.Before, looks[t.Path].Stored)),
        ];
        Step(command, redo: true);
        done.Add(() => Task.FromResult(Restep(command, redo: false)));
        // Before the moves, so one the command moved another over is free for it.
        if (await DeletedAgainAsync(command, inTheWay: false, done) is { } kept)
        {
            return await TakenBackAsync(kept, done);
        }
        if (await PutFilesAsync(EditorWords.RedoNamed(command.Name), writes, done) is { } unwritten)
        {
            return await TakenBackAsync(unwritten, done);
        }
        Words? unmoved = moving(() =>
        {
            foreach ((string from, string to) in command.Moves)
            {
                if (editors.MoveFile(from, to) is { } failed)
                {
                    return failed;
                }
                done.Add(() => Task.FromResult(moving(() => editors.MoveFile(to, from))));
            }
            return null;
        });
        if (unmoved is not null)
        {
            return await TakenBackAsync(unmoved, done);
        }
        // Once the moves are made, so a place one left is free.
        foreach (Trashing copied in command.Copied)
        {
            if (await FromTrashAsync(copied) is { } untrashed)
            {
                return await TakenBackAsync(untrashed, done);
            }
            done.Add(() => ToTrashAsync(copied));
        }
        foreach (Part part in command.Parts.Where(p => !p.First))
        {
            if (await part.Put(true) is { } failed)
            {
                return await TakenBackAsync(failed, done);
            }
            done.Add(() => part.Put(false));
        }
        foreach (Trashing copied in command.Copied)
        {
            copied.Left = await BackgroundWork.Run(() => MadeFolders.Stamps(copied.Path));
        }
        return null;
    }

    /// <summary>What a command deleted moved to the Trash again, what stood in the way of its first parts or the rest
    /// (<see cref="Trashing.InTheWay"/>), each way back added to <paramref name="done"/>: why one was not, null once each is.</summary>
    private async Task<Words?> DeletedAgainAsync(Command command, bool inTheWay, List<Func<Task<Words?>>> done)
    {
        foreach (Trashing deleted in command.Deleted.Where(d => d.InTheWay == inTheWay))
        {
            if (await ToTrashAsync(deleted) is { } kept)
            {
                return kept;
            }
            done.Add(() => FromTrashAsync(deleted));
        }
        return null;
    }

    /// <summary>Why a put was refused partway, once what it had already done is taken back, last first, so the files and the
    /// command are as they were before it began and it can be asked again; with what could not be taken back, if any.</summary>
    private static async Task<Words> TakenBackAsync(Words refused, List<Func<Task<Words?>>> done)
    {
        List<Words> left = [];
        for (int at = done.Count - 1; at >= 0; at--)
        {
            if (await done[at]() is { } unput)
            {
                left.Add(unput);
            }
        }
        return left.Count == 0 ? refused : EditorWords.NotAllPutBack(refused, Apart(left));
    }

    /// <summary>The open files' steps taken again the other way (redo, given true), to take back a put refused after it took
    /// them: each only while its next step that way is still the command's. Why one was not, null once each was.</summary>
    private Words? Restep(Command command, bool redo)
    {
        List<string> changed = [];
        foreach (TextChange text in command.Texts.Where(t => IsOpen(t.Document)))
        {
            if ((redo ? text.Document!.Text.NextRedo : text.Document!.Text.NextUndo) != text.Step)
            {
                changed.Add(text.Document.Name);
                continue;
            }
            editors.Step(text.Document, redo);
        }
        return changed.Count == 0 ? null : EditorWords.SeveralChangedSince(changed.Count, string.Join(", ", changed));
    }

    /// <summary>A command's parts that go first (<see cref="Part.First"/>), in the order taking it back (or making it again,
    /// given true) puts them.</summary>
    private static List<Part> FirstParts(Command command, bool redo) => [.. (redo ? command.Parts : command.Parts.Reverse()).Where(p => p.First)];

    /// <summary>Puts a command's parts that go first, in the order taking it back (or making it again, given true) takes
    /// them: the first refused puts back those before it, so nothing of the command has changed. Why it was refused, null
    /// once each is put; and whether one let the window go on while it was put.</summary>
    private static async Task<(Words? Why, bool Waited)> PutFirstAsync(Command command, bool redo)
    {
        List<Part> first = FirstParts(command, redo);
        bool waited = false;
        for (int at = 0; at < first.Count; at++)
        {
            Task<Words?> put = first[at].Put(redo);
            waited |= !put.IsCompleted;
            if (await put is { } failed)
            {
                return (await UnputAsync(first.GetRange(0, at), redo) is { } left ? EditorWords.ThenAlso(failed, left) : failed, waited);
            }
        }
        return (null, waited);
    }

    /// <summary>Parts put (made again, given true) taken back, last first: why those that could not be were not, null once
    /// each is.</summary>
    private static async Task<Words?> UnputAsync(List<Part> put, bool redo)
    {
        List<Words> refused = [];
        foreach (Part part in Enumerable.Reverse(put))
        {
            if (await part.Put(!redo) is { } why)
            {
                refused.Add(why);
            }
        }
        return refused.Count == 0 ? null : Apart(refused);
    }

    /// <summary>What several refusals say, one after another.</summary>
    private static Words Apart(List<Words> said) => said.Skip(1).Aggregate(said[0], EditorWords.ThenAlso);

    private void Keep(Command command)
    {
        Drop(undone);
        LetGoOfClosed([command]);
        done.Add(command);
        if (done.Count > Limit)
        {
            Command oldest = done[0];
            done.RemoveAt(0);
            Dropped(oldest);
        }
    }

    private void Drop(List<Command> commands)
    {
        List<Command> going = [.. commands];
        commands.Clear();
        going.ForEach(Dropped);
    }

    private void Dropped(Command command)
    {
        if (putting?.Command == command)
        {
            putDropped = true;
            return;
        }
        if (looked?.Command == command)
        {
            looked = null;
        }
        foreach (Part part in command.Parts)
        {
            part.Dropped?.Invoke();
        }
    }

    /// <summary>The open files' texts as they were before the command or after it (true), each through its own undo, the
    /// editor showing it putting its carets back.</summary>
    private void Step(Command command, bool redo)
    {
        foreach (TextChange text in command.Texts.Where(t => IsOpen(t.Document)))
        {
            editors.Step(text.Document!, redo);
        }
    }

    /// <summary>The files not open a command changes, as a look finds them: where each is now, the text it holds while all
    /// is as the command left it (or found it, for a redo), and whether the command made it, which only its Undo asks of
    /// (a Redo asks only that the place is free).</summary>
    private List<(string Path, TextSnapshot Text, bool Made)> Closed(Command command, bool redo)
    {
        List<(string Path, TextSnapshot Text, bool Made)> files = [];
        if (!redo)
        {
            files.AddRange(command.Created.Where(c => editors.Find(c.Path) is null).Select(c => (c.Path, c.Text, true)));
        }
        files.AddRange(command.Texts.Where(t => !IsOpen(t.Document)).Select(t => (redo ? t.Path : command.Moved(t.Path), redo ? t.Before : t.After, false)));
        return files;
    }

    /// <summary>Looks at files not open, off the window's thread, each read only when its length or last write time moved
    /// since <paramref name="earlier"/> looked: why the first not holding its text does not (gone, changed or unread), else
    /// null; with how each looked at is stored.</summary>
    private static (Words? Unlike, Dictionary<string, Look> Looks) LookAt(IReadOnlyList<(string Path, TextSnapshot Text, bool Made)> files,
        IReadOnlyDictionary<string, Look>? earlier)
    {
        Dictionary<string, Look> looks = new(PathNames.Comparer);
        foreach ((string path, TextSnapshot text, bool made) in files)
        {
            string name = Path.GetFileName(path);
            try
            {
                if (FileStamp.Of(path) is not { } stamp)
                {
                    return (made ? EditorWords.NoLongerThere(name) : EditorWords.ChangedSince(name), looks);
                }
                if (earlier?.GetValueOrDefault(path) is { } seen && seen.Stamp == stamp)
                {
                    looks[path] = seen;
                    continue;
                }
                if (FileText.Load(path) is not { } file || file.Text != text.ToString())
                {
                    return (EditorWords.ChangedSince(name), looks);
                }
                looks[path] = new Look(stamp, file with { Text = string.Empty });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return (EditorWords.CouldNotBeRead(name, RefusedException.Of(error)), looks);
            }
        }
        return (null, looks);
    }

    /// <summary>A file not open that an Undo or Redo writes off the window's thread: how it is put, and how that is taken
    /// back when a later part of the put is refused, each saying why the disk refused it, null once done.</summary>
    private sealed record FilePut(string Path, Func<Words?> Put, Func<Words?> Back);

    /// <summary>A file's text written as a look found it stored (a file a command made, as its Undo found it), taken back by
    /// writing <paramref name="back"/> the same way, or by deleting the file when that is null.</summary>
    private static FilePut Text(string path, TextSnapshot text, TextSnapshot? back, FileText? stored) =>
        new(path, () => Saved(path, text, stored), () => back is null ? OnDisk(path, deleted: true, () => File.Delete(path)) : Saved(path, back, stored));

    /// <summary>A file's text written in the form it was stored in, or, with none known, as a file the IDE makes.</summary>
    private static Words? Saved(string path, TextSnapshot text, FileText? stored) => OnDisk(path, deleted: false, () =>
        _ = stored is null ? FileText.SaveNew(path, text.ToString()) : FileText.SaveOver(path, stored, text.ToString()));

    /// <summary>How an open file is stored: its encoding, byte order mark and a CR file's breaks, its text left out.</summary>
    private static FileText StoredAs(OpenDocument document) => new(string.Empty, document.Encoding, document.HasBom, document.Separator == LineSeparator.CR);

    /// <summary>What a command deleted or copied moved back from the Trash to where the command had it, as it is there
    /// (links, modes, empty folders), a folder only a carry brings back from another disk carried off the window's thread as
    /// the window's work: why not, null once back.</summary>
    private async Task<Words?> FromTrashAsync(Trashing item)
    {
        string name = Path.GetFileName(item.Path);
        if (item.Went is not { } went)
        {
            return EditorWords.DeletedOutright(name);
        }
        try
        {
            await Trash.PutBackAsync(went with { From = item.Path }, () => Work?.Begin(MadeFolders.Carrying, WindowWords.CarryingFromTrash(name)));
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return EditorWords.CouldNotBePutBack(name, RefusedException.Of(error));
        }
        catch (OperationCanceledException)
        {
            return WindowWords.StoppedFromTrash(name);
        }
    }

    /// <summary>What a command deleted or copied moved to the Trash from where the command had it, a folder only another
    /// disk's Trash takes carried there off the window's thread as the window's work, its open files closed: why not, null
    /// once there.</summary>
    private async Task<Words?> ToTrashAsync(Trashing item)
    {
        string name = Path.GetFileName(item.Path);
        try
        {
            item.Went = await Trash.MoveAsync(item.Path, () =>
            {
                // Nothing can be saved into a folder on its way, so its tabs close as its carry begins.
                CloseUnder(item.Path);
                return Work?.Begin(MadeFolders.Carrying, WindowWords.CarryingToTrash(name));
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return EditorWords.CouldNotGoToTrash(name, RefusedException.Of(error));
        }
        catch (OperationCanceledException)
        {
            return WindowWords.StoppedToTrash(name);
        }
        CloseUnder(item.Path);
        return null;
    }

    /// <summary>Closes the open files at or under a path, gone to the Trash or on their way there.</summary>
    private void CloseUnder(string path)
    {
        foreach (OpenDocument document in editors.Documents.Where(d => PathNames.Within(d.Path, path)).ToList())
        {
            editors.CloseDeleted(document);
        }
    }

    /// <summary>A change of a file on disk, its deletion or its write: why the disk refused it, null once made.</summary>
    private static Words? OnDisk(string path, bool deleted, Action change)
    {
        try
        {
            change();
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return deleted ? EditorWords.CouldNotBeDeleted(Path.GetFileName(path), RefusedException.Of(error)) : EditorWords.CouldNotBeWritten(Path.GetFileName(path), RefusedException.Of(error));
        }
    }

    /// <summary>Puts files not open in turn (<see cref="InTurnAsync"/>), in order: why the first the disk refused was, null
    /// once each is; those put before it told to <paramref name="done"/>, to be taken back with the rest.</summary>
    private async Task<Words?> PutFilesAsync(Words what, IReadOnlyList<FilePut> files, List<Func<Task<Words?>>> done)
    {
        if (files.Count == 0)
        {
            return null;
        }
        (Words? refused, int put) = await InTurnAsync(what, [.. files.Select(f => f.Path)], wrote => Write(files, wrote));
        if (put > 0)
        {
            List<FilePut> taken = [.. files.Take(put)];
            done.Add(() => InTurnAsync(what, [.. taken.Select(f => f.Path)], wrote => Unwrite(taken, wrote)));
        }
        return refused;
    }

    /// <summary>Puts files on the calling thread, in order, <paramref name="wrote"/> told of each: why the first refused was,
    /// with how many were put before it.</summary>
    private static (Words? Refused, int Put) Write(IReadOnlyList<FilePut> files, Action<string> wrote)
    {
        for (int at = 0; at < files.Count; at++)
        {
            if (files[at].Put() is { } refused)
            {
                return (refused, at);
            }
            wrote(files[at].Path);
        }
        return (null, files.Count);
    }

    /// <summary>Takes back files put, last first, <paramref name="wrote"/> told of each: why those the disk refused were,
    /// null once each is.</summary>
    private static Words? Unwrite(IReadOnlyList<FilePut> files, Action<string> wrote)
    {
        List<Words> refused = [];
        foreach (FilePut file in Enumerable.Reverse(files))
        {
            if (file.Back() is { } why)
            {
                refused.Add(why);
                continue;
            }
            wrote(file.Path);
        }
        return refused.Count == 0 ? null : Apart(refused);
    }

    /// <summary>A file a command made, deleted with the folders made for it it leaves empty, its tab closed if it was
    /// opened since.</summary>
    private Words? Unmake(Creation made)
    {
        try
        {
            File.Delete(made.Path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return EditorWords.CouldNotBeDeleted(Path.GetFileName(made.Path), RefusedException.Of(error));
        }
        LandedFiles.TakeAwayEmpty(made.Folders);
        foreach (OpenDocument document in editors.Documents.Where(d => d.Path == made.Path).ToList())
        {
            editors.CloseDeleted(document);
        }
        return null;
    }

    /// <summary>A folder and those over it that are not there, which what is made in it makes, the highest first.</summary>
    internal static IReadOnlyList<string> NotThere(string folder)
    {
        List<string> missing = [];
        for (string? at = folder; at is not null && !Directory.Exists(at); at = Path.GetDirectoryName(at))
        {
            missing.Insert(0, at);
        }
        return missing;
    }

    private bool IsOpen(OpenDocument? document) => document is not null && editors.Documents.Contains(document);

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static Command? Find(List<Command> commands, OpenDocument? document, bool redo)
    {
        for (int i = commands.Count - 1; i >= 0; i--)
        {
            Command command = commands[i];
            if (document is null
                || command.Texts.Any(t => t.Document == document && (redo ? document.Text.NextRedo : document.Text.NextUndo) == t.Step))
            {
                return command;
            }
        }
        return null;
    }

    /// <summary>A file not open as a look found it: its stamp, which a later look compares before it reads the file again,
    /// and how it is stored (its text left out), which its Undo or Redo writes it in.</summary>
    private sealed record Look(FileStamp Stamp, FileText Stored);

    /// <summary>What a command did: its name ("Rename Foo to Bar"), each file's text before and after it (at the path the
    /// file had then; an open file's with the undo step that made it), the files it moved, in order, the files it made, the
    /// files it deleted, the files and folders it copied, and what else it changed.</summary>
    public sealed class Command(Words name, IReadOnlyList<TextChange> texts, IReadOnlyList<(string From, string To)> moves, IReadOnlyList<Creation>? created = null,
        IReadOnlyList<Part>? parts = null, IReadOnlyList<Trashing>? deleted = null, IReadOnlyList<Trashing>? copied = null)
    {
        public IReadOnlyList<Creation> Created { get; } = created ?? [];

        public IReadOnlyList<Trashing> Deleted { get; } = deleted ?? [];

        public IReadOnlyList<Trashing> Copied { get; } = copied ?? [];

        public IReadOnlyList<Part> Parts { get; } = parts ?? [];

        /// <summary>Its name as Undo names it, in each reader's language.</summary>
        public Words Name { get; } = name;

        public IReadOnlyList<TextChange> Texts { get; } = texts;

        public IReadOnlyList<(string From, string To)> Moves { get; } = moves;

        /// <summary>The folders it made over where its moves and copies went, each over the next: its Undo takes away those it
        /// leaves empty.</summary>
        public IReadOnlyList<string> MadeOver { get; init; } = [];

        /// <summary>What its Undo does not put back (a database rolled back), a sentence said as Undo asks and once it is done;
        /// null for nothing.</summary>
        public Words? Leaves { get; init; }

        /// <summary>When it was last begun, made, taken back or made again, a timestamp of Stopwatch's: what the files'
        /// own steps are set against (<see cref="Latest"/>).</summary>
        public long At { get; internal set; }

        /// <summary>Why its last put from an editor of a file it left was refused, which those editors' Undo and Redo then pass
        /// over; null once it is put.</summary>
        public Words? PassedOver { get; internal set; }

        /// <summary>The editors whose files it left where the person declined its Undo or Redo, held no longer than each.</summary>
        private readonly ConditionalWeakTable<OpenDocument, object> declined = [];

        /// <summary>Whether the person declined its Undo or Redo in a file's editor (<see cref="Decline"/>), which then
        /// passes it over; forgotten once it is put.</summary>
        public bool DeclinedIn(OpenDocument document) => declined.TryGetValue(document, out _);

        internal void Decline(OpenDocument document) => declined.AddOrUpdate(document, document);

        internal void ClearDeclines() => declined.Clear();

        /// <summary>Where a path is once the command's moves are made.</summary>
        public string Moved(string path)
        {
            foreach ((string from, string to) in Moves)
            {
                path = PathNames.Moved(path, from, to);
            }
            return path;
        }
    }

    /// <summary>A file a command made, with the text it wrote there.</summary>
    public sealed record Creation(string Path, TextSnapshot Text)
    {
        /// <summary>The folders over it the command made for it, the highest first: its Undo takes away each it leaves empty
        /// (<see cref="LandedFiles.TakeAwayEmpty"/>), and its Redo's write makes them again as the command's did.</summary>
        public IReadOnlyList<string> Folders { get; init; } = [];

        /// <summary>How the file was stored as its Undo took it away (its text left out), which its Redo writes it in
        /// again; null before.</summary>
        public FileText? Stored { get; set; }
    }

    /// <summary>A file or folder a command takes to the Trash one way and brings back from there the other, kept as where the
    /// Trash put it, never its bytes. One it deleted (one a rename moved another over), at its path as the command began, its
    /// Undo moves back once the moves are taken back, and its Redo moves to the Trash again before they are made; one it
    /// copied, at its path as the command left it, its Undo moves to the Trash before the moves are taken back, and its Redo
    /// moves back once they are made. Each goes to the Trash only while it is as it was last left; one the Trash keeps
    /// nowhere Passenger can find refuses its way back.</summary>
    public sealed class Trashing(string path, Trashed? went)
    {
        public string Path { get; } = path;

        /// <summary>Where the Trash put it last; null before it went there, and where the Trash keeps it nowhere Passenger can
        /// find.</summary>
        public Trashed? Went { get; internal set; } = went;

        /// <summary>Each file under it as it was last left where the command had it (<see cref="MadeFolders.Stamps"/>), which
        /// its move to the Trash finds again first: a copy's as the copy made it, a deletion's once Undo put it back, null
        /// until then.</summary>
        internal Dictionary<string, (long Length, DateTime Written)>? Left { get; set; }

        /// <summary>Whether it stood where a part that goes first (<see cref="Part.First"/>) puts something: it goes to the
        /// Trash before the parts, and comes back once they are taken back.</summary>
        public bool InTheWay { get; internal set; }
    }

    /// <summary>Something besides files a command changed (a run configuration's changes kept with the folder), named as the
    /// question before Undo names it: why it cannot be taken back (or made again, given true) now, null when it can; and
    /// how it is put as it was before the command (false) or after it (true), null once put, else why it could not be,
    /// the window going on while a put that takes long (a folder carried to another volume) works off its thread.</summary>
    public sealed record Part(Words Name, Func<bool, Words?> Blocked, Func<bool, Task<Words?>> Put)
    {
        /// <summary>Put before the command's files and moves, whichever way it goes, so that its failure leaves the rest of
        /// the command as it was: a part the disk may refuse (a folder moved).</summary>
        public bool First { get; init; }

        /// <summary>What its Undo (or its Redo, given true) would not put back now of what putting it did, as <see cref="Command.Leaves"/>
        /// says of the whole command; null for nothing.</summary>
        public Func<bool, Words?>? Leaves { get; init; }

        /// <summary>The folder it moves, let go of with those the command moves before it is put (<see cref="LetGo"/>); null
        /// for none.</summary>
        public string? Folder { get; init; }

        /// <summary>Why it cannot be taken back (or made again, given true) now, from what it reads of the disk at length,
        /// read off the window's thread; null when it can.</summary>
        public Func<bool, Task<Words?>>? Read { get; init; }

        /// <summary>Lets go of what it keeps to be made again, once its command has left the history.</summary>
        public Action? Dropped { get; init; }
    }

    /// <summary>A file not open a queued change was made in: its path as the command began and where it was written, its
    /// texts before and after, and whether they differ.</summary>
    private sealed record ChangeMade(string Began, string At, TextSnapshot Before, TextSnapshot After, bool Changed);

    /// <summary>One file's text changed by a command: the open file (null for one changed on disk, or closed since) and the
    /// undo step its change is there.</summary>
    public sealed record TextChange(OpenDocument? Document, string Path, TextSnapshot Before, TextSnapshot After, object? Step)
    {
        public OpenDocument? Document { get; private set; } = Document;

        /// <summary>Lets go of its file once that is closed, which is never open again: it would stay whole in memory with the command.</summary>
        internal void LetGo() => Document = null;
    }

    /// <summary>A command being made: what it changes is followed until it is disposed, then kept when it is one of
    /// several files, a file not open or open for it alone, or a move.</summary>
    public sealed class Recording : IDisposable
    {
        private readonly CommandHistory history;
        private readonly EditorArea editors;
        private readonly Words name;
        private readonly Dictionary<OpenDocument, (string Path, object? Step, TextSnapshot Text)> open;
        private readonly bool ownWrites;
        // Taking only what it writes: each open file it watched, as it was then, and the change it made in each taken so far.
        private readonly Dictionary<OpenDocument, (string Path, object? Step, TextSnapshot Text, long Place)> writing = [];
        private readonly Dictionary<OpenDocument, Written> wrote = [];
        /// <summary>Those it watches that took what it wrote on the disk (<see cref="OnTookDisk"/>).</summary>
        private readonly HashSet<OpenDocument> fromDisk = [];
        /// <summary>Each file not open it watched or wrote, by its path as the command began: its text before (none for one it
        /// made) and its text after, when the command gave it (<see cref="Wrote"/>) or made it (<see cref="Change"/>), else
        /// read once it ends.</summary>
        private readonly Dictionary<string, (TextSnapshot? Before, TextSnapshot? After)> closed = [];
        /// <summary>How each of them it watched was stored (its text left out), for one a file of no text took the place of.</summary>
        private readonly Dictionary<string, FileText> stored = [];
        /// <summary>The files it watched that were there and hold no text, by their paths as the command began: never in
        /// <see cref="closed"/>, whose files without a text before are ones it made.</summary>
        private readonly HashSet<string> held = new(PathNames.Comparer);
        /// <summary>What keeps those, and a file of no text it made or put in a text's place, by their bytes, and its folder.</summary>
        private LandedFiles? bytes;
        private string? bytesIn;
        /// <summary>The folders not there over each file not open it was about to make, by the file's path as the command
        /// began, the highest first: the folders it makes for it (<see cref="Creation.Folders"/>).</summary>
        private readonly Dictionary<string, IReadOnlyList<string>> folders = [];
        /// <summary>The changes of files not open it has yet to make (<see cref="Change"/>), in order, each by the file's path
        /// as the command began.</summary>
        private readonly List<(string Began, Func<string, string> Change)> queued = [];
        /// <summary>Where it made each change of <see cref="queued"/>, with the file's path as the command began.</summary>
        private readonly Dictionary<string, string> madeAt = new(PathNames.Comparer);
        /// <summary>What names its writes in Local History (a refactoring's change set): over the window while it changes
        /// files on the window's thread, then only over its own writes of files not open, made off it.</summary>
        private readonly List<LocalHistory.Activity> naming = [];
        private readonly TaskCompletionSource ending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<(string From, string To)> moves = [];

        /// <summary>The folders it made over where its moves and copies went (<see cref="Command.MadeOver"/>).</summary>
        private readonly List<string> madeOver = [];
        private readonly List<Trashing> deletions = [];
        private readonly List<Trashing> copies = [];
        private readonly List<Part> parts = [];
        private List<TextChange>? openTaken;
        // The files the gate let it write (EditorArea.ClearAsync), never asked of again.
        private readonly HashSet<string> cleared = new(PathNames.Comparer);
        // Whether it has said it writes a file since the open files were last taken.
        private bool writes = true;
        private bool ended;
        private bool takenBack;
        /// <summary>When it began, a timestamp of Stopwatch's, so what is typed meanwhile in a file it leaves is newer than
        /// the command (<see cref="Command.At"/>).</summary>
        internal long Started { get; } = Stopwatch.GetTimestamp();

        internal Recording(CommandHistory history, EditorArea editors, Words name, bool ownWrites)
        {
            this.history = history;
            this.editors = editors;
            this.name = name;
            this.ownWrites = ownWrites;
            open = ownWrites ? [] : editors.Documents.ToDictionary(d => d, d => (d.Path, d.Text.NextUndo, d.Text.Snapshot));
            history.making.Add(this);
        }

        /// <summary>The command's name, as Undo names it.</summary>
        public Words Name => name;

        /// <summary>What the command's Undo does not put back (<see cref="Command.Leaves"/>).</summary>
        public Words? Leaves { get; set; }

        /// <summary>Done once the recording is disposed, the command kept when it is one.</summary>
        public Task Ended => ending.Task;

        /// <summary>Whether a file not open is one the command has made, watched or written: a change of it the command
        /// makes later is on its own text.</summary>
        public bool Owns(string path) => closed.ContainsKey(Began(path)) || held.Contains(Began(path)) || madeAt.ContainsKey(path);

        /// <summary>Whether it has changed what Undo there would take: in a file's editor (<paramref name="document"/>), the
        /// change that file's next undo step takes; with no file, anything.</summary>
        internal bool Changed(OpenDocument? document)
        {
            if (document is null)
            {
                return moves.Count > 0 || closed.Count > 0 || held.Count > 0 || queued.Count > 0 || madeAt.Count > 0 || parts.Count > 0 || deletions.Count > 0 || copies.Count > 0
                    || (ownWrites ? wrote.Count > 0 || writing.Any(w => w.Key.Text.NextUndo != w.Value.Step) : Steps().Count > 0);
            }
            object? next = document.Text.NextUndo;
            if (ownWrites)
            {
                return (wrote.TryGetValue(document, out Written? made) && made.Change.Step == next)
                    || (writing.TryGetValue(document, out (string Path, object? Step, TextSnapshot Text, long Place) watched) && watched.Step != next && !fromDisk.Contains(document));
            }
            return Steps().Any(t => t.Document == document && t.Step == next);
        }

        /// <summary>The open files' changes as it stands: those taken, unless it has said it writes another since.</summary>
        private List<TextChange> Steps() => writes || openTaken is null ? OpenChanges() : openTaken;

        /// <summary>A file not open the command is about to write, at its path now: its text now, for the undo to put back;
        /// or one not there yet that it is about to make, for the undo to take away; or, for one that is there and holds no text, in
        /// a tab showing something else of it or not, its bytes (<see cref="LandedFiles.Hold"/>). One the command moved is kept by the
        /// path it had as the command began, where its undo moves it back before putting its text there.</summary>
        public void Watch(string path)
        {
            writes = true;
            string began = Began(path);
            if (editors.Documents.FirstOrDefault(d => d.Path == path) is { HoldsText: true } document)
            {
                if (ownWrites && writing.TryAdd(document, (began, document.Text.NextUndo, document.Text.Snapshot, document.Text.UndoPlace)))
                {
                    document.TookDisk += OnTookDisk;
                }
                return;
            }
            if (closed.ContainsKey(began) || held.Contains(began))
            {
                return;
            }
            if (!File.Exists(path))
            {
                closed[began] = (null, null);
                Unmade(began, path);
            }
            else if (FileText.Load(path) is { } file)
            {
                closed[began] = (TextSnapshot.From(file.Text), null);
                stored[began] = file with { Text = string.Empty };
            }
            else
            {
                Held(path, Bytes?.Hold([path], throughLinks: true));
            }
        }

        /// <summary>What keeps the bytes of the command's files that hold no text, for a change that reads and writes them off the window's
        /// thread to keep one before it does (<see cref="LandedFiles.Hold"/>), told here after (<see cref="Held"/>); null where nothing keeps any.</summary>
        public LandedFiles? Bytes
        {
            get
            {
                if (bytes is null && history.KeepsBytes is { } keeps)
                {
                    bytesIn = keeps.Folder();
                    bytes = new LandedFiles(bytesIn);
                }
                return bytes;
            }
        }

        /// <summary>A file there that holds no text, whose bytes are kept, or were not for <paramref name="unkept"/>: never one the command made.</summary>
        public void Held(string path, Words? unkept)
        {
            held.Add(Began(path));
            if (unkept is not null)
            {
                IdeErrors.Write($"{name.English} keeps no undo of {path}: {unkept.English}");
            }
        }

        /// <summary>Lets go of the files it holds the bytes of that <paramref name="which"/> names, by their paths as the command began.</summary>
        private void LetGoOf(Func<string, bool> which)
        {
            if (held.RemoveWhere(path => which(path)) > 0)
            {
                bytes?.Drop(which);
            }
        }

        /// <summary>A file another program made for the command (dotnet new), in folders the command made for it, the highest first, as
        /// <see cref="Made(string)"/> notes them of a file still to be made.</summary>
        public void Made(string path, IReadOnlyList<string> under)
        {
            string began = Began(path);
            if (closed.TryAdd(began, (null, null)) && under.Count > 0)
            {
                folders.TryAdd(began, under);
            }
        }

        /// <summary>Notes the folders not there over a file not there yet that the command is about to make
        /// (<see cref="folders"/>).</summary>
        private void Unmade(string began, string path)
        {
            if (File.Exists(path))
            {
                return;
            }
            IReadOnlyList<string> missing = Path.GetDirectoryName(Path.GetFullPath(path)) is { } into ? NotThere(into) : [];
            if (missing.Count > 0)
            {
                folders.TryAdd(began, missing);
            }
        }

        /// <summary>Moves a file or folder with its open files as part of the command (<see cref="EditorArea.MoveFile(string, string)"/>),
        /// which its Undo moves back: the moves it takes are those it makes here alone, never one made meanwhile by the
        /// person, another command or an Undo. Null once moved, else why not, nothing moved.</summary>
        public Words? Move(string from, string to)
        {
            IReadOnlyList<string> missing = NotThere(Path.GetDirectoryName(Path.GetFullPath(to))!);
            Words? failed = editors.MoveFile(from, to, out FileMove? made);
            if (made is not null)
            {
                madeOver.AddRange(missing);
                moves.Add((made.From, made.To));
            }
            return failed;
        }

        /// <summary>Moves back what it has moved, the last first, each move it takes back leaving the command: the moves still
        /// made once one could not go back, with why (none when all are back).</summary>
        public (IReadOnlyList<(string From, string To)> Kept, Words? Refused) MoveBack()
        {
            while (moves.Count > 0)
            {
                (string from, string to) = moves[^1];
                if (editors.MoveFile(to, from) is { } refused)
                {
                    return ([.. moves], EditorWords.CouldNotGoBack(Path.GetFileName(to), Path.GetFileName(from), refused));
                }
                moves.RemoveAt(moves.Count - 1);
            }
            LandedFiles.TakeAwayEmpty(madeOver);
            madeOver.Clear();
            return ([], null);
        }

        /// <summary>A file or folder the command moved to the Trash (one a rename moves another over), at its path now, with
        /// where it went there (<see cref="Trash.Move"/>; null where the Trash keeps it nowhere Passenger can find), which its
        /// Undo moves back: nothing of what it holds is kept. One the command copied there leaves the command with what it
        /// copied under it, the Trash keeping them: Undo has nothing to bring back for it.</summary>
        public void Deleted(string path, Trashed? went)
        {
            string began = Began(path);
            foreach (string under in closed.Keys.Where(p => PathNames.Within(p, began)).ToList())
            {
                closed.Remove(under);
            }
            LetGoOf(p => PathNames.Within(p, began));
            bool copied = copies.Any(c => PathNames.Same(c.Path, path));
            copies.RemoveAll(c => PathNames.Within(c.Path, path));
            if (!copied)
            {
                deletions.Add(new Trashing(began, went));
            }
        }

        /// <summary>What the command moved to the Trash by now stood in the way of its parts that go first
        /// (<see cref="Trashing.InTheWay"/>).</summary>
        public void ClearedTheWay() => deletions.ForEach(deleted => deleted.InTheWay = true);

        /// <summary>Moves back out of the Trash what the command moved there from a path now (<see cref="Deleted"/>), as Undo
        /// would, which leaves the command: null once back, else why not, where it stays for Undo to bring back.</summary>
        public async Task<Words?> PutBackAsync(string path)
        {
            string began = Began(path);
            if (deletions.FirstOrDefault(d => PathNames.Same(d.Path, began)) is not { } deleted)
            {
                return EditorWords.NotMovedToTrash(Path.GetFileName(path));
            }
            if (await history.FromTrashAsync(deleted) is { } refused)
            {
                return refused;
            }
            deletions.Remove(deleted);
            return null;
        }

        /// <summary>Folders made for what the command copied into them, the highest first (<see cref="Command.MadeOver"/>).</summary>
        public void Over(IReadOnlyList<string> folders) => madeOver.AddRange(folders);

        /// <summary>A file or folder the command made by copying another, or wrote whole too large for Undo to hold its text (an
        /// export), at its path now, kept as each file in it was left (<see cref="MadeFolders.Stamps"/>, read off the window's
        /// thread), never its bytes: its Undo moves it to the Trash while it is as the command left it, and its Redo moves it
        /// back from there.</summary>
        public async Task CopiedAsync(string path)
        {
            // Kept before the read, so an Undo meanwhile waits for the command.
            Trashing copied = new(path, null);
            copies.Add(copied);
            copied.Left = await BackgroundWork.Run(() => MadeFolders.Stamps(path));
        }

        /// <summary>A file not open that the command, or its language server a moment before, made empty for the command to
        /// fill (TypeScript's Move to a new file): one the command made, which its Undo takes away.</summary>
        public void Made(string path)
        {
            string began = Began(path);
            if (closed.TryAdd(began, (null, null)))
            {
                Unmade(began, path);
            }
        }

        /// <summary>A file not open the command wrote, at its path now, with its text before and after as the command had
        /// them, kept as they are: neither is read again. One it watched before keeps the text it had then.</summary>
        public void Wrote(string path, TextSnapshot before, TextSnapshot after) => Keep(Began(path), before, after);

        /// <summary>A file not open the command changes, at its path now, by a change of its text that any thread may run:
        /// made off the window's thread, after the changes queued before it, once the command writes (<see cref="WriteAsync"/>),
        /// the file read there once and written in its own encoding, its texts kept for Undo; none written where one is read-only
        /// by where it lies (<see cref="ReadOnlyFiles"/>). One the command moves meanwhile is changed where it went.</summary>
        public void Change(string path, Func<string, string> change) => queued.Add((Began(path), change));

        /// <summary>What names the command's writes in Local History (a refactoring's change set): its saves on the window's
        /// thread until it writes the files not open, then those writes alone.</summary>
        public void Naming(LocalHistory.Activity? during)
        {
            if (during is not null)
            {
                naming.Add(during);
            }
        }

        /// <summary>A file not open the command watched left out of it: its write never landed, so it changed nothing.</summary>
        public void Unwritten(string path)
        {
            closed.Remove(Began(path));
            LetGoOf(p => PathNames.Same(p, Began(path)));
        }

        /// <summary>The files it watched under a folder the command made whole, which a part of its own takes away and
        /// makes again (<see cref="Also"/>), left out of its texts and the files it made.</summary>
        public void Leave(string folder)
        {
            foreach (string path in closed.Keys.Where(p => PathNames.IsUnder(p, folder)).ToList())
            {
                closed.Remove(path);
            }
            LetGoOf(p => PathNames.IsUnder(p, folder));
            queued.RemoveAll(q => PathNames.IsUnder(q.Began, folder));
            deletions.RemoveAll(d => PathNames.IsUnder(d.Path, folder));
            copies.RemoveAll(c => PathNames.IsUnder(c.Path, folder));
            foreach (OpenDocument document in writing.Keys.Concat(wrote.Keys).Where(d => PathNames.IsUnder(d.Path, folder)).ToList())
            {
                document.TookDisk -= OnTookDisk;
                writing.Remove(document);
                wrote.Remove(document);
            }
        }

        /// <summary>What the command changed in the open files, taken as it stands now: what is typed later, while it writes
        /// files not open or waits for them to land, is no part of it, the open files taken again only once it says it writes
        /// another (<see cref="Watch"/>). Taking only what it writes, the open files it wrote since the last take are taken,
        /// and those it writes later are taken from what they hold then.</summary>
        public void TakeOpen()
        {
            if (!ownWrites)
            {
                if (writes || openTaken is null)
                {
                    openTaken = OpenChanges();
                    writes = false;
                }
                return;
            }
            foreach ((OpenDocument document, (string path, object? step, TextSnapshot text, long place)) in writing)
            {
                document.TookDisk -= OnTookDisk;
                // One the disk gave its text is taken already, whatever was typed over it since.
                if (!fromDisk.Contains(document) && editors.Documents.Contains(document) && document.Text.NextUndo is { } now && now != step)
                {
                    Take(document, path, step, text, place);
                }
            }
            writing.Clear();
            fromDisk.Clear();
        }

        /// <summary>A file it watches took what the command wrote on the disk: a step of the command's, where what is typed is the
        /// person's. Another write after one of its own alone joins it; one over the person's own steps does not, and the command
        /// can't be taken back until those are.</summary>
        private void OnTookDisk(object? sender, OpenDocument.DiskTaken over)
        {
            OpenDocument document = (OpenDocument)sender!;
            fromDisk.Add(document);
            if (!wrote.TryGetValue(document, out Written? first) || first.Change.Step == over.Step)
            {
                Take(document, writing[document].Path, over.Step, over.Text, over.Place);
                TextChange change = wrote[document].Change;
                wrote[document] = wrote[document] with { PutBack = change.After.ToString() == change.Before.ToString() };
            }
        }

        /// <summary>The change an open file's last step made over <paramref name="step"/> taken, joined with the command's before it
        /// where that is the step it was made over, so one Undo takes back both.</summary>
        private void Take(OpenDocument document, string path, object? step, TextSnapshot before, long place)
        {
            wrote.TryGetValue(document, out Written? first);
            if (first is not null && first.Change.Step == step)
            {
                document.Text.JoinUndoSince(first.Place);
            }
            first ??= new Written(new TextChange(document, path, before, before, null), place);
            wrote[document] = first with { Change = first.Change with { After = document.Text.Snapshot, Step = document.Text.NextUndo } };
        }

        /// <summary>The open files' changes of a command taking only what it writes, but those put back since.</summary>
        private List<TextChange> WrittenOpen() => [.. wrote.Values.Where(w => !w.PutBack).Select(w => w.Change)];

        /// <summary>A command's change of an open file, with where the file's undo stood before it (<see cref="TextDocument.UndoPlace"/>).</summary>
        private sealed record Written(TextChange Change, long Place)
        {
            /// <summary>Whether its writes on the disk left the text as it was before them: a change that failed.</summary>
            public bool PutBack { get; init; }
        }

        /// <summary>Waits for the saves still landing of the files not open it watched (<see cref="EditorArea.LandedAsync(IEnumerable{string}, Action{Words}?)"/>,
        /// <paramref name="waiting"/> told which), the open files' changes taken first (<see cref="TakeOpen"/>) and each file
        /// whose save never landed left out (<see cref="Unwritten"/>): those files, with why.</summary>
        public async Task<IReadOnlyList<(string Path, Exception Refused)>> LandedAsync(Action<Words>? waiting)
        {
            (string Path, Exception Refused)? refused = await WriteAsync();
            IReadOnlyList<(string Path, Exception Refused)> unlanded = await EditorArea.LandedAsync([.. closed.Keys, .. held, .. madeAt.Keys], waiting);
            foreach ((string path, _) in unlanded)
            {
                closed.Remove(madeAt.GetValueOrDefault(path) ?? path);
            }
            await TakeIntoCopiesAsync();
            return refused is { } first ? [first, .. unlanded] : unlanded;
        }

        /// <summary>The files not open it wrote in what it copied made part of the copies, which Undo takes to the Trash whole and
        /// Redo brings back so. One somebody wrote since is not taken for its own, so Undo leaves that copy alone.</summary>
        private async Task TakeIntoCopiesAsync()
        {
            foreach (Trashing copied in copies.ToList())
            {
                (string Path, string Text)[] given = [.. closed.Where(c => c.Value.After is not null && PathNames.Within(c.Key, copied.Path)).Select(c => (c.Key, c.Value.After!.ToString()))];
                if (given.Length == 0 || copied.Left is not { } left)
                {
                    continue;
                }
                Array.ForEach(given, g => closed.Remove(g.Path));
                copied.Left = await BackgroundWork.Run(() =>
                {
                    Dictionary<string, (long Length, DateTime Written)> now = MadeFolders.Stamps(copied.Path);
                    return left.ToDictionary(l => l.Key, l => now.TryGetValue(l.Key, out (long Length, DateTime Written) stamp)
                        && given.Any(g => PathNames.Same(g.Path, Path.Join(copied.Path, l.Key)) && FileText.Load(g.Path)?.Text == g.Text) ? stamp : l.Value, left.Comparer);
                });
            }
        }

        /// <summary>The gate over files the command is about to change, open or not (<see cref="EditorArea.ClearAsync"/>), for a
        /// command that changes them itself, asked before it changes any: null to go on, else why not. Those it lets through are
        /// not asked of again as the command writes.</summary>
        public async Task<Words?> ClearAsync(IReadOnlyCollection<string> paths)
        {
            if (await editors.ClearAsync(paths) is { } held)
            {
                return held;
            }
            // As the open documents among them are named, which the writes' own gate looks for.
            cleared.UnionWith(paths.Select(PathNames.Canonical));
            return null;
        }

        /// <summary>Makes the changes queued so far (<see cref="Change"/>) off the window's thread, in order, the open files'
        /// changes taken first (<see cref="TakeOpen"/>): the first file the disk refused, with why, the changes after it left
        /// unmade; else null. None is written where an open file it changed has another text on disk, whose save would hold back:
        /// the rest would be on disk without it.</summary>
        public async Task<(string Path, Exception Refused)?> WriteAsync()
        {
            TakeOpen();
            // The gate takes the open files it changed too, whose saves would go over what another program holds.
            List<OpenDocument> edited = [.. (ownWrites ? WrittenOpen() : Steps()).Select(t => t.Document!)];
            List<string> clearing = [.. queued.Select(q => Now(q.Began)), .. edited.Select(d => d.Path)];
            clearing.RemoveAll(cleared.Contains);
            if (clearing.Count > 0 && await editors.ClearAsync(clearing) is { } held)
            {
                queued.Clear();
                Unname();
                return (clearing.FirstOrDefault(p => editors.HeldElsewhere(p) is not null) ?? clearing[0], new FileRefusedException(held));
            }
            cleared.UnionWith(clearing);
            // One that took its text from the disk has no save to hold back.
            edited.RemoveAll(d => !d.IsModified);
            if (edited.Count > 0 && (await editors.TakeDiskTextsAsync(edited, CancellationToken.None)).Unsaved is [(OpenDocument newer, _), ..])
            {
                queued.Clear();
                Unname();
                return (newer.Path, new FileRefusedException(EditorWords.ChangedOnDisk));
            }
            if (queued.Count == 0)
            {
                Unname();
                return null;
            }
            List<(string Began, string At, Func<string, string> Change)> files = [.. queued.Select(q => (q.Began, Now(q.Began), q.Change))];
            queued.Clear();
            // From here Local History names only these writes, not what is saved meanwhile.
            LocalHistory.Activity? named = naming.FirstOrDefault();
            Unname();
            // None is written where one is read-only by where it lies (a package's), whatever queued it.
            if (files.Select(f => f.At).FirstOrDefault(ReadOnlyFiles.Holds) is { } kept)
            {
                return (kept, new IOException(ReadOnlyFiles.Refused(kept, Path.GetFileName(kept))?.English));
            }
            (List<ChangeMade> made, (string Path, Exception Refused)? refused) = await history.InTurnAsync(name, [.. files.Select(f => f.At).Distinct(PathNames.Comparer)], wrote =>
            {
                using IDisposable? own = named?.Own();
                return Make(files, wrote);
            });
            Took(made);
            return refused;
        }

        /// <summary>Something besides files the command changed, taken back and made again with them; the command is kept
        /// for it however few files it changed.</summary>
        public void Also(Part part) => parts.Add(part);

        /// <summary>Takes back all the command has done once it is refused partway, so none of it stays and no Undo is
        /// kept: what it queued is never written, what it copied goes to the Trash, its moves go back, the open files
        /// take back their steps, the files not open it wrote, made or deleted are put as they were off the window's
        /// thread, and its parts are put back. Why it was <paramref name="refused"/>, with what could not be put back
        /// (a file changed since, or opened since with edits not saved).</summary>
        public async Task<Words> TakenBackAsync(Words refused)
        {
            if (takenBack)
            {
                return refused;
            }
            takenBack = true;
            queued.Clear();
            Unname();
            if (ownWrites)
            {
                TakeOpen();
            }
            List<TextChange> texts = ownWrites ? WrittenOpen() : Steps();
            List<Words> left = [];
            // First, so what the command moved or deleted can go back where a copy stands.
            foreach (Trashing copied in Enumerable.Reverse(copies))
            {
                if (await history.ToTrashAsync(copied) is { } kept)
                {
                    left.Add(kept);
                }
            }
            copies.Clear();
            // Where each is now, so before its moves go back; one moved since it was kept is where no bytes of it are.
            LetGoOf(path => !PathNames.Same(Now(path), path));
            // Opened since and edited: its tab would keep the edits over what this puts back.
            HashSet<string> edited = new(closed.Keys.Concat(held).Where(path => editors.Find(Now(path)) is { IsModified: true }), PathNames.Comparer);
            left.AddRange(edited.Select(path => EditorWords.EditsNotSaved(Path.GetFileName(Now(path)))));
            LetGoOf(edited.Contains);
            if (bytes is { } keeping && await history.InTurnAsync(name, [.. held], wrote => PutBytesBack(keeping, wrote)) is { } unwritten)
            {
                left.Add(unwritten);
            }
            LetGoOfBytes();
            held.Clear();
            if (MoveBack().Refused is { } unmoved)
            {
                left.Add(unmoved);
            }
            foreach (TextChange text in texts)
            {
                if (!editors.Documents.Contains(text.Document!) || text.Document!.Text.NextUndo != text.Step)
                {
                    left.Add(EditorWords.ChangedSince(text.Document!.Name));
                    continue;
                }
                editors.Step(text.Document, redo: false);
            }
            // Once its moves are back, so each goes where it was as the command began.
            foreach (Trashing deleted in Enumerable.Reverse(deletions))
            {
                if (await history.FromTrashAsync(deleted) is { } unput)
                {
                    left.Add(unput);
                }
            }
            List<(string At, TextSnapshot? Before, TextSnapshot? After, FileText? Stored, IReadOnlyList<string> Folders)> files =
                [.. closed.Where(c => !edited.Contains(c.Key)).Select(c => (Now(c.Key), c.Value.Before, c.Value.After, stored.GetValueOrDefault(c.Key), folders.GetValueOrDefault(c.Key) ?? []))];
            closed.Clear();
            folders.Clear();
            madeAt.Clear();
            deletions.Clear();
            if (files.Count > 0)
            {
                left.AddRange(await history.InTurnAsync(name, [.. files.Select(f => f.At)], wrote => PutBack(files, wrote)));
            }
            foreach (OpenDocument made in editors.Documents.Where(d => files.Any(f => f.Before is null && PathNames.Same(f.At, d.Path)) && !File.Exists(d.Path)).ToList())
            {
                editors.CloseDeleted(made);
            }
            foreach (Part part in Enumerable.Reverse(parts))
            {
                if (await part.Put(false) is { } unput)
                {
                    left.Add(unput);
                }
            }
            parts.Clear();
            return left.Count == 0 ? refused : EditorWords.NotAllPutBack(refused, Apart(left));
        }

        /// <summary>Ends the recording, keeping the command when it is one. Changes it queued and never wrote (a command
        /// stopped on a refusal after them) are made first, in turn, off the window's thread, as <see cref="WriteAsync"/>
        /// makes them, the command still being made until they are; a file the disk refuses there goes to the IDE's log.</summary>
        public void Dispose()
        {
            if (ended)
            {
                return;
            }
            ended = true;
            if (queued.Count > 0)
            {
                IdeErrors.Observe(WrittenThenEndAsync());
                return;
            }
            End();
        }

        private async Task WrittenThenEndAsync()
        {
            try
            {
                if (await WriteAsync() is (string path, Exception refused))
                {
                    IdeLog.Write(IdeLog.Ide, $"{name.English} ended with changes it had not written, and {Path.GetFileName(path)} could not be written: {refused.Message}");
                }
            }
            finally
            {
                End();
            }
        }

        private void End()
        {
            history.making.Remove(this);
            try
            {
                Finish();
            }
            finally
            {
                ending.SetResult();
                history.Ended?.Invoke(history, EventArgs.Empty);
            }
        }

        /// <summary>Keeps the command when it is one, and not taken back.</summary>
        private void Finish()
        {
            Unname();
            if (takenBack)
            {
                return;
            }
            Command made = new(name, [], [.. moves]);
            // One moved as well stays as it is: the bytes are kept by where a file is, and its move is taken back after them.
            LetGoOf(path => !PathNames.Same(made.Moved(path), path));
            if (ownWrites)
            {
                TakeOpen();
            }
            List<TextChange> texts = ownWrites ? WrittenOpen() : openTaken ?? OpenChanges();
            List<Creation> created = [];
            foreach ((string path, (TextSnapshot? before, TextSnapshot? given)) in closed)
            {
                string at = made.Moved(path);
                if (given is not null)
                {
                    if (before is null)
                    {
                        created.Add(new Creation(at, given) { Folders = FoldersFor(path, at) });
                    }
                    else
                    {
                        texts.Add(new TextChange(null, path, before, given, null));
                    }
                }
                else if (before is null)
                {
                    if (!File.Exists(at))
                    {
                        continue;
                    }
                    if (FileText.Load(at)?.Text is { } written)
                    {
                        created.Add(new Creation(at, TextSnapshot.From(written)) { Folders = FoldersFor(path, at) });
                    }
                    else
                    {
                        Kept(at, () => Bytes?.Made(at, FoldersFor(path, at)));
                    }
                }
                else if (File.Exists(at))
                {
                    if (FileText.Load(at)?.Text is not { } after)
                    {
                        Kept(at, () => Bytes?.Replaced(at, AsStored(before, stored.GetValueOrDefault(path))));
                    }
                    else if (after != before.ToString())
                    {
                        texts.Add(new TextChange(null, path, before, TextSnapshot.From(after), null));
                    }
                }
            }
            if (bytes is { } landed)
            {
                foreach ((string path, Exception unread) in landed.Took([]))
                {
                    IdeErrors.Write($"{name.English} keeps no undo of {path}: {unread.Message}");
                }
                if (landed.Paths.Count > 0)
                {
                    parts.Add(history.KeepsBytes!.Value.Part(landed, bytesIn!, name));
                }
                else
                {
                    LetGoOfBytes();
                }
            }
            if (texts.Count > 1 || texts.Any(t => t.Document is null || editors.Goes(t.Document)) || moves.Count > 0 || created.Count > 0 || parts.Count > 0 || deletions.Count > 0
                || copies.Count > 0)
            {
                history.Keep(new Command(name, texts, made.Moves, created, [.. parts], [.. deletions], [.. copies]) { At = Started, Leaves = Leaves, MadeOver = [.. madeOver] });
            }
        }


        /// <summary>A file's bytes kept as it ends, or why they could not be, which leaves it out of Undo.</summary>
        private void Kept(string path, Action keep)
        {
            try
            {
                keep();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                IdeErrors.Write($"{name.English} keeps no undo of {path}: {error.Message}");
            }
        }

        private void LetGoOfBytes()
        {
            if (bytesIn is { } folder)
            {
                MadeFolders.Forget(folder);
            }
            (bytes, bytesIn) = (null, null);
        }

        private static byte[] AsStored(TextSnapshot text, FileText? how) =>
            FileText.Encoded(text.ToString(), how?.Encoding ?? new System.Text.UTF8Encoding(false), how?.HasBom == true, how?.CrBreaks == true);

        /// <summary>The files of no text the command wrote given their bytes of before, on the calling thread: why one could not be, null once each is.</summary>
        private static Words? PutBytesBack(LandedFiles kept, Action<string> wrote)
        {
            IReadOnlyList<(string Path, Exception Unread)> unread = kept.Took([]);
            return kept.Put(redo: false, wrote) ?? (unread is [(string path, Exception why), ..] ? EditorWords.CouldNotBePutBack(Path.GetFileName(path), RefusedException.Of(why)) : null);
        }

        /// <summary>The folders it made for a file it made, by its path as the command began, those over it where it ended.</summary>
        private IReadOnlyList<string> FoldersFor(string began, string at) =>
            folders.TryGetValue(began, out IReadOnlyList<string>? made) ? [.. made.Where(f => PathNames.IsUnder(at, f))] : [];

        /// <summary>Where a file was as the command began, before the moves it made since.</summary>
        private string Began(string path) => Enumerable.Reverse(moves).Aggregate(path, (at, move) => PathNames.Moved(at, move.To, move.From));

        /// <summary>Where a file the command began with is once the moves it made since.</summary>
        private string Now(string began) => moves.Aggregate(began, (at, move) => PathNames.Moved(at, move.From, move.To));

        private void Keep(string began, TextSnapshot before, TextSnapshot after)
        {
            // Kept by its bytes, whatever its text is taken for.
            if (!held.Contains(began))
            {
                closed[began] = (closed.TryGetValue(began, out (TextSnapshot? Before, TextSnapshot? After) watched) ? watched.Before : before, after);
            }
        }

        /// <summary>The files a write made kept for Undo: one it left as it was only when the command made it.</summary>
        private void Took(IEnumerable<ChangeMade> made)
        {
            foreach (ChangeMade file in made.Where(m => m.Changed || closed.ContainsKey(m.Began)))
            {
                Keep(file.Began, file.Before, file.After);
                madeAt[file.At] = file.Began;
            }
        }

        private void Unname()
        {
            naming.ForEach(n => n.Dispose());
            naming.Clear();
        }

        /// <summary>Makes queued changes of files not open on the calling thread, in order: each file read once, its changes
        /// run over its text in turn and written once, in its encoding, where it changed, <paramref name="wrote"/> told. The
        /// first the disk refused, with why, ends it.</summary>
        private static (List<ChangeMade> Made, (string Path, Exception Refused)? Refused) Make(IReadOnlyList<(string Began, string At, Func<string, string> Change)> files,
            Action<string> wrote)
        {
            List<ChangeMade> made = [];
            foreach (IGrouping<string, (string Began, string At, Func<string, string> Change)> file in files.GroupBy(f => f.Began, PathNames.Comparer))
            {
                string at = file.First().At;
                try
                {
                    if (FileText.Load(at) is not { } loaded)
                    {
                        continue;
                    }
                    string text = file.Aggregate(loaded.Text, (now, change) => change.Change(now));
                    bool changed = text != loaded.Text;
                    if (changed)
                    {
                        FileText.SaveOver(at, loaded, text);
                    }
                    TextSnapshot before = TextSnapshot.From(loaded.Text);
                    made.Add(new ChangeMade(file.Key, at, before, changed ? TextSnapshot.From(text) : before, changed));
                    wrote(at);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return (made, (at, error));
                }
            }
            return (made, null);
        }

        /// <summary>Puts files not open as they were before a command taken back, on the calling thread, <paramref name="wrote"/>
        /// told of each: one it wrote given its text before while it holds the text written (any, for one only watched), and
        /// one it made deleted with the folders made for it it leaves empty. Why each that could not be was not.</summary>
        private static List<Words> PutBack(IReadOnlyList<(string At, TextSnapshot? Before, TextSnapshot? After, FileText? Stored, IReadOnlyList<string> Folders)> files, Action<string> wrote)
        {
            List<Words> left = [];
            foreach ((string at, TextSnapshot? before, TextSnapshot? after, FileText? was, IReadOnlyList<string> made) in files)
            {
                string name = Path.GetFileName(at);
                try
                {
                    if (!File.Exists(at))
                    {
                        if (before is not null)
                        {
                            left.Add(EditorWords.NoLongerThere(name));
                        }
                        continue;
                    }
                    if (before is null)
                    {
                        File.Delete(at);
                        LandedFiles.TakeAwayEmpty(made);
                        wrote(at);
                        continue;
                    }
                    if (FileText.Load(at) is not { } now)
                    {
                        // A file of no text in its place.
                        FileText.Restore(at, AsStored(before, was));
                        wrote(at);
                        continue;
                    }
                    if (now.Text == before.ToString())
                    {
                        continue;
                    }
                    if (after is not null && now.Text != after.ToString())
                    {
                        left.Add(EditorWords.ChangedSince(name));
                        continue;
                    }
                    FileText.SaveOver(at, now, before.ToString());
                    wrote(at);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    left.Add(EditorWords.CouldNotBePutBack(name, RefusedException.Of(error)));
                }
            }
            return left;
        }

        /// <summary>Each open file the command changed: its text before and now, and the undo step that made it now.</summary>
        private List<TextChange> OpenChanges()
        {
            List<TextChange> texts = [];
            foreach ((OpenDocument document, (string path, object? step, TextSnapshot text)) in open)
            {
                if (editors.Documents.Contains(document) && document.Text.NextUndo is { } now && now != step)
                {
                    texts.Add(new TextChange(document, path, text, document.Text.Snapshot, now));
                }
            }
            return texts;
        }
    }
}
