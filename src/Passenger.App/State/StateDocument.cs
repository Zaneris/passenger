using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.State;

/// <summary>What a kind of document knows of its own shape: the steps that bring a file an older build wrote up to
/// this build's, and how to bring into range a value read from a file it did not write (a hand edit, a later build's).</summary>
public interface IStateDocument<TSelf> where TSelf : class, IStateDocument<TSelf>, new()
{
    /// <summary>Each step takes a document from the version of its index to the next, the first from a file written
    /// before documents had versions; the version this build writes is their count.</summary>
    static abstract IReadOnlyList<Action<JsonObject>> Upgrades { get; }

    /// <summary>The properties (by their C# names) whose lists are sets, in no order and with no repeats: a change merges as
    /// what it added and took away, so what another side added or took away meanwhile stays. Any other list is one value,
    /// taken whole from the side that changed it, as its order may matter.</summary>
    static virtual IReadOnlyList<string> Sets => [];

    /// <summary>A cache whose values are replaced whole, never mutated, and whose current version needs no
    /// <see cref="Renamed"/> step. Its text for merging can wait until the first write.</summary>
    static virtual bool IsSnapshot => false;

    /// <summary>Gives what a file of any version keeps under a name since replaced (an action's former id) the name it has
    /// now, so a change is written under that name alone, the former one dropped: a build that still writes the former may
    /// share the file.</summary>
    static virtual void Renamed(JsonObject document)
    {
    }

    /// <summary>What the person arranged in the state folder (<paramref name="own"/>) joined with what the folder's .passenger
    /// holds (<paramref name="shared"/>), <paramref name="last"/> the person's as it last moved in (<see cref="Joining"/>).</summary>
    static virtual TSelf Joined(TSelf own, TSelf shared, TSelf last, Joining joining) => Joining.Whole(own, shared, last);

    /// <summary>The value with whatever this build cannot use brought into range, or back to its default.</summary>
    TSelf Clamped();
}

/// <summary>One file of the store, read the first time it is wanted and clamped. A change is written a moment later,
/// off the UI thread, or as Passenger ends where that comes first (<see cref="StateStore.LandWaiting"/>), through a temporary
/// file flushed to disk and moved over the old one; it is merged over what the file holds then, so a value this build does
/// not know, or one another Passenger changed, stays. The file is read and written under the lock every Passenger on the
/// same state honours (<see cref="StateFile.Hold"/>). A write that fails keeps its change waiting and is tried again. A value of a kind its property cannot take is passed over alone; a file
/// that does not read is set aside as <c>.bad</c>, never written over; each logged and said in a window keeping its state
/// there.</summary>
public sealed class StateDocument<T> where T : class, IStateDocument<T>, new()
{
    /// <summary>How long a change waits before it is written, so a burst of them (a drag, an edit moving breakpoints)
    /// is written once.</summary>
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(500);

    /// <summary>The waits before a write that failed is tried again, each longer, as Windows refuses a move over a file
    /// another program has open a moment sharing no deletion; past the last, the change waits for the next one,
    /// <see cref="Flush"/> or Passenger's end (<see cref="StateStore.LandWaiting"/>).</summary>
    private static readonly TimeSpan[] Again = [.. new[] { 250, 500, 1000, 2000, 4000, 8000 }.Select(ms => TimeSpan.FromMilliseconds(ms))];

    private readonly string? formerly;

    /// <summary>How the file keeps the paths the value holds: from the folder's top in a folder's .passenger, whole elsewhere.</summary>
    private readonly KeptPaths? paths;

    /// <summary>Whether the folder the file is kept in the .passenger of is gone, null for a file kept elsewhere: a change
    /// then has nowhere to go and is let go.</summary>
    private readonly Func<bool>? gone;

    /// <summary>Whether the file is read as <see cref="KeptUnwritten"/> reads it and never written, for a window keeping no
    /// state: what it sets is held in memory alone.</summary>
    private readonly bool unwritten;
    private readonly bool repositorys;
    private readonly object writing;
    private readonly object gate = new();
    private T? value;
    private bool kept;

    /// <summary>The value last read or set, as written: a change to the same is none.</summary>
    private Lazy<string>? latest;

    /// <summary>The file as this side last read or wrote it, held under <see cref="writing"/>: what differs from it in a
    /// change is what this side changed.</summary>
    private Lazy<string>? known;

    private Lazy<string>? pending;
    private bool scheduled;

    /// <summary>The tries of the change waiting that failed since one last landed or a change was set, under
    /// <see cref="gate"/>.</summary>
    private int failed;

    private bool readOnly;

    /// <summary>The write Passenger's end makes of a change still waiting, given how long it may wait for the lock.</summary>
    private readonly Action<TimeSpan> landing;

    /// <summary>Whether Passenger's end holds this side's change as waiting (<see cref="StateFile.Waits"/>), under
    /// <see cref="gate"/>.</summary>
    private bool landsAtEnd;

    /// <summary>A document at a path; <paramref name="formerly"/> is the file an older build kept the same value in, read
    /// while this one does not exist yet and left where it is; <paramref name="paths"/>, how the file keeps paths;
    /// <paramref name="gone"/>, whether its folder is gone, asked of <paramref name="paths"/> where they are given;
    /// <paramref name="unwritten"/>, to write nothing where it is; <paramref name="repositorys"/>, a repository's own file (<see cref="Leaves"/>).</summary>
    internal StateDocument(string path, string? formerly = null, KeptPaths? paths = null, Func<bool>? gone = null, bool unwritten = false, bool repositorys = false)
    {
        this.repositorys = repositorys;
        this.unwritten = unwritten;
        readOnly = unwritten;
        Path = path;
        this.formerly = formerly;
        this.paths = paths;
        this.gone = gone ?? (paths is null ? null : () => paths.Gone);
        writing = StateFile.Lock(path);
        landing = left => Write(heldFor: left);
    }

    public string Path { get; }

    /// <summary>The value: as read and clamped, the defaults when there is no file or it did not read, or as set last.</summary>
    public T Value
    {
        get
        {
            Load();
            return value!;
        }
    }

    /// <summary>Whether a value is kept, read from the file or set since, rather than only the defaults.</summary>
    public bool IsKept
    {
        get
        {
            Load();
            return kept;
        }
    }

    /// <summary>The value the file keeps as read and clamped now, on any thread, as <see cref="Value"/> reads it: null where
    /// none is kept (no file, or one that did not read). The document takes none of it in.</summary>
    public T? KeptNow()
    {
        (T found, bool isKept) = ReadClamped();
        return isKept ? found : null;
    }

    /// <summary>The value the file at a path keeps, read and clamped now on any thread by a reader that writes nothing where
    /// the file is (a state another Passenger keeps): held by the file's lock only where one was made, for the read alone,
    /// and a file that does not read left where it is, said in the log alone. Null where none is kept.</summary>
    public static T? KeptUnwritten(string path, KeptPaths? paths = null)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            return ReadHeld(path, paths, makesLock: false).Clamped();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException || StateFile.DoesNotRead(error))
        {
            StateFile.Log($"{path} did not read ({error.Message}): nothing is taken from it, and it is left as it is");
            return null;
        }
    }

    /// <summary>Keeps a value, written a moment later, or as Passenger ends where that comes first, unless it is the one
    /// kept already and written, or being tried again.</summary>
    public void Set(T next)
    {
        Load();
        value = next;
        kept = true;
        Lazy<string> text = TextOf(next);
        lock (gate)
        {
            if (text.IsValueCreated && latest is { IsValueCreated: true } && text.Value == latest.Value && (pending is null || scheduled))
            {
                return;
            }
            latest = text;
            pending = latest;
            failed = 0;
            LandsAtEnd();
            if (scheduled)
            {
                return;
            }
            scheduled = true;
        }
        WriteAfter(Delay);
    }

    /// <summary>A value's text as written: a snapshot's made only as it is first wanted, by the writer under its lock, and
    /// made again after a try that threw; any other value's at once, as it may change after.</summary>
    private static Lazy<string> TextOf(T snapshot) => T.IsSnapshot
        ? new Lazy<string>(() => JsonSerializer.Serialize(snapshot, StateFile.Options), LazyThreadSafetyMode.PublicationOnly)
        : new Lazy<string>(JsonSerializer.Serialize(snapshot, StateFile.Options));

    /// <summary>Writes a change still waiting, now, on the caller's thread: as the window closes, since the process does
    /// not wait for a timer. One that fails is tried again while the process runs, the log saying it is lost if
    /// none lands.</summary>
    public void Flush() => Write(flushing: true);

    /// <summary>A change of this side's about to be put in the file's place, holding this side's value and nothing it has not
    /// read: the written file's stamp, by which a look at the file later knows it holds nothing new. Raised on the writing
    /// thread, under the document's lock.</summary>
    public event Action<FileStamp>? Wrote;

    /// <summary>Reads the file again, once a change still waiting is written: what another Passenger wrote since comes
    /// in. A change that could not be written, a file gone or one not reading leaves the value as it is (this is no first
    /// read, which sets a bad one aside), one not reading said so. Whether the value changed; where not,
    /// <see cref="RereadRefused"/> says whether the file is to be read again.</summary>
    public bool Reread()
    {
        RereadRefused = false;
        if (!RemoteVolume.Reaches(Path))
        {
            return false;
        }
        Load();
        if (!Write())
        {
            // This side's change, which the file lacks, stays the value until it lands.
            return false;
        }
        lock (writing)
        {
            if ((readOnly && !unwritten) || !File.Exists(Path))
            {
                return false;
            }
            T read;
            try
            {
                read = ReadHeld(Path, paths, makesLock: !unwritten).Clamped();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                RereadRefused = true;
                return false;
            }
            catch (Exception error) when (StateFile.DoesNotRead(error))
            {
                StateFile.Unread(Path, error);
                return false;
            }
            StateFile.Reads(Path);
            string text = JsonSerializer.Serialize(read, StateFile.Options);
            known = new Lazy<string>(text);
            if (text == latest?.Value)
            {
                return false;
            }
            latest = known;
            value = read;
            kept = true;
            return true;
        }
    }

    /// <summary>Whether the last <see cref="Reread"/> was refused the file (another program holds it, as Windows lets it), so
    /// what it holds now is known to no one here until it is read again.</summary>
    public bool RereadRefused { get; private set; }

    /// <summary>The file's value as read and clamped now, on any thread, without taking it in.</summary>
    public T Peek() => ReadClamped().Value;

    /// <summary>Changes the value as the file holds it now, with this side's change still waiting (one whose write was
    /// refused) over it, and writes the change at once, merged over the file as a <see cref="Set"/>'s is, on any thread:
    /// for a document no window keeps. A document a window keeps is changed through <see cref="Set"/>. Whether the file holds
    /// it now.</summary>
    public bool ChangeNow(Func<T, T> change)
    {
        lock (writing)
        {
            (T read, _, Lazy<string> original) = ReadNow();
            string text = original.Value;
            Lazy<string>? waiting;
            lock (gate)
            {
                waiting = pending;
            }
            // The change waiting is in no file yet, so this one, which takes its place, is made over it.
            T from = read;
            if (waiting is not null)
            {
                JsonObject merged = StateFile.Merged(
                    (JsonObject)JsonNode.Parse(text)!,
                    T.Upgrades.Count,
                    known?.Value,
                    waiting.Value,
                    T.Sets);
                from = StateFile.Read<T>(path: null, merged).Clamped();
            }

            known = original;
            string mine = JsonSerializer.Serialize(change(from).Clamped(), StateFile.Options);
            lock (gate)
            {
                pending = mine == text ? null : new Lazy<string>(mine);
                failed = 0;
            }
            return mine == text || (!readOnly && Write());
        }
    }

    /// <summary>The value, read off the UI thread the first time and taken in on it, for a document large enough that
    /// reading it there would hold the window up (a solution's project caches, megabytes each).</summary>
    public async Task<T> ValueAsync()
    {
        UiThread.Check();
        if (value is null)
        {
            (T Value, bool Kept, Lazy<string> Known) read = await BackgroundWork.Run(ReadNow);
            if (value is null)
            {
                Take(read);
            }
        }
        return value!;
    }

    private void Load()
    {
        // The value and what was set last are the UI thread's; only the writing crosses to another.
        UiThread.Check();
        if (value is null)
        {
            Take(ReadNow());
        }
    }

    /// <summary>The file's value as read and clamped, whether one was kept, and its text: on any thread.</summary>
    private (T Value, bool Kept, Lazy<string> Known) ReadNow()
    {
        (T read, bool isKept) = ReadClamped();
        return (read, isKept, TextOf(read));
    }

    /// <summary>Reads the value without serializing it for a later merge.</summary>
    private (T Value, bool Kept) ReadClamped()
    {
        lock (writing)
        {
            string? file = File.Exists(Path) ? Path : formerly is not null && File.Exists(formerly) ? formerly : null;
            T? read = file is null ? null : Read(file);
            return ((read ?? new T()).Clamped(), read is not null);
        }
    }

    private void Take((T Value, bool Kept, Lazy<string> Known) read)
    {
        lock (writing)
        {
            kept = read.Kept;
            value = read.Value;
            known = read.Known;
            latest = known;
        }
    }

    /// <summary>A file's value, or null when it did not read: it is then set aside, or when it cannot be, left alone and
    /// not written over this run.</summary>
    private T? Read(string file)
    {
        if (unwritten)
        {
            return KeptUnwritten(file, file == Path ? paths : null);
        }
        try
        {
            return file == Path ? ReadHeld(file, paths) : StateFile.Read<T>(file, Upgraded(File.ReadAllText(file), null).Document);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            readOnly |= file == Path;
            StateFile.Log($"{file} could not be read ({error.Message}): the defaults stand, and it is not written this run");
            return null;
        }
        catch (Exception error) when (StateFile.DoesNotRead(error))
        {
            if (file == Path && Leaves())
            {
                StateFile.Unread(file, error);
                return null;
            }
            readOnly |= !StateFile.SetAside(file, error, StateWords.DefaultsStand) && file == Path;
            return null;
        }
    }

    /// <summary>Whether the file, which does not read, is left where it is and nothing written over it until it reads: a repository's own,
    /// or one in a folder's .passenger Git left a merge conflict in, which is resolved there.</summary>
    private bool Leaves() => repositorys || (gone is not null && StateFile.InConflict(Path));

    /// <summary>A write refused by a file that is left as it is (<see cref="Leaves"/>), its change waiting until the file reads.</summary>
    private sealed class LeftUnread() : IOException("it does not read, and is left as it is");

    /// <summary>Read a current snapshot straight from UTF-8. Upgrades, other encodings, values needing recovery and a file
    /// keeping its paths from a folder's top (<paramref name="paths"/>) go through the ordinary reader, from the same bytes
    /// taken under the file lock.</summary>
    private static T ReadHeld(string path, KeptPaths? paths, bool makesLock = true)
    {
        string? report = makesLock ? path : null;
        if (!T.IsSnapshot || paths is not null)
        {
            string text = StateFile.ReadHeld(path, File.ReadAllText, makesLock);
            return StateFile.Read<T>(report, Upgraded(text, paths).Document);
        }

        byte[] bytes = StateFile.ReadHeld(path, File.ReadAllBytes, makesLock);
        if (StateFile.Current<T>(report, bytes) is { } current)
        {
            return current;
        }

        using StreamReader reader = new(new MemoryStream(bytes));
        return StateFile.Read<T>(report, Upgraded(reader.ReadToEnd(), null).Document);
    }

    private void WriteAfter(TimeSpan wait) => IdeErrors.Observe(Task.Delay(wait).ContinueWith(_ => Write(), TaskScheduler.Default));

    /// <summary>Writes the change waiting, if there is one, merged over the file as it is now. Given
    /// <paramref name="heldFor"/>, it waits no longer than that for a try of this side's own or for another Passenger's
    /// lock; else as long as its own takes and <see cref="StateFile.HeldFor"/> for the lock. Whether none waits after: one
    /// whose write failed, or that was not tried in time, waits again (<see cref="Failed"/>).</summary>
    private bool Write(bool flushing = false, TimeSpan? heldFor = null)
    {
        if (!Monitor.TryEnter(writing, heldFor ?? Timeout.InfiniteTimeSpan))
        {
            return false;
        }
        try
        {
            Lazy<string>? change;
            int tries;
            lock (gate)
            {
                change = pending;
                pending = null;
                scheduled = false;
                tries = failed;
            }
            if (change is null || readOnly)
            {
                Landed();
                return true;
            }
            if (gone?.Invoke() == true)
            {
                lock (gate)
                {
                    // Should the folder come back, what is set next is written, the same value too.
                    latest = null;
                }
                Landed();
                return true;
            }
            // A snapshot skipped the comparison in Set. Only a write needs its previous value as JSON.
            string mine;
            string? before;
            try
            {
                mine = change.Value;
                before = known?.Value;
            }
            catch (Exception error) when (StateFile.DoesNotRead(error))
            {
                Failed(change, error, flushing);
                return false;
            }

            if (T.IsSnapshot && mine == before)
            {
                Landed();
                return true;
            }
            try
            {
                using FileStream held = StateFile.Hold(Path, heldFor ?? StateFile.HeldFor);
                for (int left = Merges; ; left--)
                {
                    FileStamp? read = FileStamp.Of(Path);
                    if (OnDisk() is not { } disk)
                    {
                        Landed();
                        return true;
                    }
                    JsonObject merged = StateFile.Merged(disk.Document, Math.Max(disk.Version, T.Upgrades.Count), before, mine, T.Sets);
                    Action<FileStamp>? placing = Wrote is { } told && Holds(merged, mine) ? told : null;
                    // A program that takes no lock (a pull) may have put another in its place since the read, which this one would write over.
                    if (StateFile.Replace(Path, paths?.ToDisk(merged, typeof(T), StateFile.Options) ?? merged, placing, unless: () => left > 0 && FileStamp.Of(Path) != read))
                    {
                        break;
                    }
                }
                known = change;
                Landed();
                if (tries > 0)
                {
                    lock (gate)
                    {
                        failed = 0;
                    }
                    StateFile.Log($"{Path} was written after {Numbers.Said(tries)} tries failed");
                }
                return true;
            }
            catch (LeftUnread) when (heldFor is not null)
            {
                StateFile.Log($"{Path} did not read as Passenger ended, and is left as it is: a change of this side's is lost");
                Landed();
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Failed(change, error, flushing);
                return false;
            }
        }
        finally
        {
            Monitor.Exit(writing);
        }
    }

    /// <summary>How often a write is merged anew as the file changed since it was read, before it is put over it anyway.</summary>
    private const int Merges = 5;

    /// <summary>Has Passenger's end write this side's change waiting, if it ends first. Under <see cref="gate"/>.</summary>
    private void LandsAtEnd()
    {
        if (!landsAtEnd)
        {
            landsAtEnd = true;
            StateFile.Waits(this, Path, landing);
        }
    }

    /// <summary>Passenger's end has nothing of this side's to write, unless a change was set while the last was written.</summary>
    private void Landed()
    {
        lock (gate)
        {
            if (pending is null)
            {
                landsAtEnd = false;
                StateFile.Landed(this);
            }
        }
    }

    /// <summary>A change whose write failed waits again, unless one set since holds it, and is tried after the next of
    /// <see cref="Again"/>'s waits, a flush's from the first, and as Passenger ends; the log says so at its first failure,
    /// once its tries are spent, and at a flush.</summary>
    private void Failed(Lazy<string> change, Exception error, bool flushing)
    {
        TimeSpan? wait = null;
        int tries;
        lock (gate)
        {
            pending ??= change;
            failed = flushing ? 1 : failed + 1;
            tries = failed;
            if (!scheduled && tries <= Again.Length)
            {
                wait = Again[tries - 1];
                scheduled = true;
            }
            LandsAtEnd();
        }
        if (flushing)
        {
            StateFile.Log($"{Path} could not be written as it was flushed ({error.Message}): it is tried again while Passenger runs, and as it ends");
        }
        else if (tries == 1)
        {
            StateFile.Log($"{Path} could not be written ({error.Message}): it is tried again, {Numbers.Said(Again.Length)} times over {Durations.Said(Again.Aggregate(TimeSpan.Zero, (all, one) => all + one))} at most");
        }
        else if (tries == Again.Length + 1)
        {
            StateFile.Log($"{Path} still could not be written ({error.Message}): its change waits for the next one, or the window's close");
        }
        if (wait is { } after)
        {
            WriteAfter(after);
        }
    }

    /// <summary>Whether a document about to be written holds, as this build reads it, this side's value and nothing else.</summary>
    private static bool Holds(JsonObject written, string mine)
    {
        try
        {
            return JsonSerializer.Serialize(StateFile.Read<T>(path: null, written).Clamped(), StateFile.Options) == mine;
        }
        catch (Exception error) when (StateFile.DoesNotRead(error))
        {
            return false;
        }
    }

    /// <summary>The file as it is now, brought up to this build's version, with the version it was written at: an empty
    /// one when there is none, and null when it did not read and could not be set aside; <see cref="LeftUnread"/> where it is left as it is.</summary>
    private (JsonObject Document, int Version)? OnDisk()
    {
        if (!File.Exists(Path))
        {
            return ([], 0);
        }
        string text = File.ReadAllText(Path);
        try
        {
            return Upgraded(text, paths);
        }
        catch (Exception error) when (StateFile.DoesNotRead(error))
        {
            if (Leaves())
            {
                StateFile.Unread(Path, error);
                throw new LeftUnread();
            }
            if (StateFile.SetAside(Path, error, StateWords.InForceWritten))
            {
                return ([], 0);
            }
            readOnly = true;
            return null;
        }
    }

    /// <summary>A file's text as a document of this build's version and names, its paths whole (<paramref name="paths"/>),
    /// with the version it was written at.</summary>
    [VerbatimWords("a state file read wrongly, set aside as .bad and named in the log")]
    private static (JsonObject Document, int Version) Upgraded(string text, KeptPaths? paths)
    {
        if (JsonNode.Parse(text, documentOptions: LenientJson.Document) is not JsonObject document)
        {
            throw new JsonException("it is not a JSON object");
        }
        int version = document["version"] switch
        {
            null => 0,
            JsonValue number when number.TryGetValue(out int read) && read >= 0 => read,
            _ => throw new JsonException("its version is not a whole number"),
        };
        for (int step = version; step < T.Upgrades.Count; step++)
        {
            T.Upgrades[step](document);
        }
        T.Renamed(document);
        return (paths?.FromDisk(document) ?? document, version);
    }
}

/// <summary>What every document shares: its JSON, its file's lock in this process, the writing and setting aside of
/// its file, and the merge of a change over what the file holds.</summary>
internal static class StateFile
{
    /// <summary>Readable JSON: indented, camelCase, enums by name, characters as they are.</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new EnumNames(strict: false) },
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    /// <summary><see cref="Options"/> for what stands over a person's own: a choice this build does not have reads as none at all.</summary>
    private static readonly JsonSerializerOptions Strict = StrictOptions();

    private static readonly ConcurrentDictionary<string, object> Locks = new(StringComparer.Ordinal);

    private static JsonSerializerOptions StrictOptions()
    {
        JsonSerializerOptions strict = new(Options);
        // The first converter that takes a type is the one used.
        strict.Converters.Insert(0, new EnumNames(strict: true));
        return strict;
    }

    /// <summary>The one lock for a file in this process, however many documents (windows) keep it.</summary>
    public static object Lock(string path) => Locks.GetOrAdd(path, _ => new object());

    /// <summary>How long a document's write waits for another Passenger on the same state to let go of its file
    /// (<see cref="Hold"/>).</summary>
    public static readonly TimeSpan HeldFor = TimeSpan.FromSeconds(5);

    /// <summary>A file held against every other Passenger on the same state while this one reads, merges and replaces it, so
    /// each change starts from the other's: a lock file beside it (its path and ".lock"), open sharing nothing, waited for
    /// up to <paramref name="limit"/>, past which the refusal is thrown; made where there is none, unless
    /// <paramref name="makesLock"/> is false, a reader's that writes nothing there.</summary>
    public static FileStream Hold(string path, TimeSpan limit, bool makesLock = true)
    {
        string held = path + ".lock";
        if (makesLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(held)!);
        }
        long began = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return new FileStream(held, makesLock ? FileMode.OpenOrCreate : FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (Stopwatch.GetElapsedTime(began) < limit)
            {
                Thread.Sleep(5);
            }
        }
    }

    /// <summary>Whether a refusal of <see cref="Hold"/> is another Passenger's holding the file, as an IOException's HResult
    /// says it: Windows' sharing or lock violation, EWOULDBLOCK's number on Linux and on macOS; not a disk's refusal.</summary>
    public static bool HeldElsewhere(IOException refused) => OperatingSystem.IsWindows()
        ? refused.HResult is SharingViolation or LockViolation
        : refused.HResult == (OperatingSystem.IsMacOS() ? MacWouldBlock : LinuxWouldBlock);

    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);
    private const int LinuxWouldBlock = 11;
    private const int MacWouldBlock = 35;

    /// <summary>A document's file read whole under its <see cref="Hold"/>, so the read is never in the way of another
    /// Passenger's write (Windows refuses a move over a file a program has open sharing no deletion, as this read does, and
    /// any move where the file system has no POSIX semantics); read without it where it is not had in time, or where its
    /// lock file cannot be made (a folder closed to writes, which no Passenger writes), or is not there for a reader that
    /// makes none (<paramref name="makesLock"/> false), as no Passenger that locks has written the file.</summary>
    public static TResult ReadHeld<TResult>(string path, Func<string, TResult> read, bool makesLock)
    {
        FileStream? held = null;
        try
        {
            held = makesLock || File.Exists(path + ".lock") ? Hold(path, HeldFor, makesLock) : null;
        }
        catch (IOException refused)
        {
            Log($"{path} is read without its lock, which another Passenger held past {Durations.Said(HeldFor)} ({refused.Message})");
        }
        catch (UnauthorizedAccessException)
        {
        }
        using (held)
        {
            return read(path);
        }
    }

    public static void Log(string line) => IdeErrors.Write($"State: {line}");

    /// <summary>The documents whose change waits, not yet written or after a write that failed, each with its file and the
    /// write that tries it again.</summary>
    private static readonly ConcurrentDictionary<object, (string Path, Action<TimeSpan> Write)> Unwritten = new();

    /// <summary>How long Passenger's end tries again the changes still waiting, <see cref="LandingPause"/> apart.</summary>
    private static readonly TimeSpan LandingLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LandingPause = TimeSpan.FromMilliseconds(50);

    /// <summary>A document's change waiting, not yet written or after a write that failed, written as Passenger ends by
    /// <paramref name="write"/>, given how long it may wait for another Passenger's lock.</summary>
    public static void Waits(object document, string path, Action<TimeSpan> write) => Unwritten[document] = (path, write);

    /// <summary>A document with no change waiting.</summary>
    public static void Landed(object document) => Unwritten.TryRemove(document, out _);

    /// <summary>Writes each change waiting, one not yet written or after a write that failed, <see cref="LandingPause"/>
    /// apart, until all have landed or <see cref="LandingLimit"/> has passed, a write waiting for another Passenger's lock
    /// only as long as is left of it, and logs those still waiting as lost.</summary>
    public static void LandWaiting()
    {
        long began = Stopwatch.GetTimestamp();
        while (!Unwritten.IsEmpty)
        {
            foreach ((string _, Action<TimeSpan> write) in Unwritten.Values)
            {
                TimeSpan left = LandingLimit - Stopwatch.GetElapsedTime(began);
                write(left > TimeSpan.Zero ? left : TimeSpan.Zero);
            }
            if (Unwritten.IsEmpty || Stopwatch.GetElapsedTime(began) >= LandingLimit)
            {
                break;
            }
            Thread.Sleep(LandingPause);
        }
        foreach ((string path, Action<TimeSpan> _) in Unwritten.Values)
        {
            Log($"{path} could not be written before Passenger ended: its change is lost");
        }
    }

    /// <summary>Whether an exception is a file's not reading: its JSON, its shape, or a value of the wrong kind.</summary>
    public static bool DoesNotRead(Exception error) =>
        error is JsonException or InvalidOperationException or ArgumentException or NotSupportedException or FormatException;

    /// <summary>What no window has said yet of the files that did not read (set aside, read again, a value passed over),
    /// each with the file and what a window says of it, and the file a click there shows.</summary>
    private static readonly List<(string File, Words Said, string Kept)> Unsaid = [];

    /// <summary>What was last said of each file's values passed over, and of its not reading again, by its path, under
    /// <see cref="Unsaid"/>: each is said once, and again only once it changed or the file read whole between.</summary>
    private static readonly Dictionary<string, (Words? Passed, Words? Unread)> LastSaid = new(StringComparer.Ordinal);

    /// <summary>Raised on any thread once there is something for a window keeping its state there to say.</summary>
    public static event Action? NewsNow;

    /// <summary>What a window keeping its state in a folder says of the files there that did not read that no window has
    /// said yet, which are then said, with the file each click shows: the person's settings in a .bad file, a hand edit
    /// passed over, are never news only to the log.</summary>
    public static IReadOnlyList<(Words Said, string Kept)> TakeUnsaid(string root)
    {
        lock (Unsaid)
        {
            List<(string File, Words Said, string Kept)> taken = [.. Unsaid.Where(u => PathNames.IsUnder(u.File, Path.GetFullPath(root)))];
            Unsaid.RemoveAll(taken.Contains);
            return [.. taken.Select(t => (t.Said, t.Kept))];
        }
    }

    /// <summary>Moves a file that did not read to its <c>.bad</c> name (numbered past one there already), and logs and
    /// says it with what <paramref name="stands"/> in its place; false when it could not be moved.</summary>
    public static bool SetAside(string file, Exception reason, Words stands)
    {
        string bad = file + ".bad";
        for (int n = 2; File.Exists(bad); n++)
        {
            bad = string.Create(CultureInfo.InvariantCulture, $"{file}.{n}.bad");
        }
        string why = Why(reason).English;
        try
        {
            File.Move(file, bad);
            Log($"{file} did not read ({why}): set aside as {Path.GetFileName(bad)}, and {stands.English}");
            Tell(file, StateWords.SetAside(Words.Verbatim(Path.GetFileName(file)), stands, Words.Verbatim(bad)), bad);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log($"{file} did not read ({why}) and could not be set aside ({error.Message}): it is not written this run");
            return false;
        }
    }

    /// <summary>A file that does not read and stays where it is, logged and said, once for each way it does not: the values in
    /// force stand until it reads.</summary>
    public static void Unread(string file, Exception reason)
    {
        Words why = InConflict(file) ? StateWords.InConflict : Why(reason);
        Words said = StateWords.Unread(Words.Verbatim(Path.GetFileName(file)), why);
        lock (Unsaid)
        {
            (Words? Passed, Words? Unread) last = LastSaid.GetValueOrDefault(file);
            if (last.Unread == said)
            {
                return;
            }
            LastSaid[file] = (last.Passed, said);
        }
        Log($"{file} does not read ({why.English}): the values in force stand");
        Tell(file, said, file);
    }

    /// <summary>Whether a file holds a merge conflict as Git leaves one, its markers among its lines; false where it can't be read.</summary>
    public static bool InConflict(string file)
    {
        try
        {
            return File.ReadLines(file).Any(line => line.StartsWith("<<<<<<< ", StringComparison.Ordinal));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A file read whole: what is said next of its not reading is news again.</summary>
    public static void Reads(string file)
    {
        lock (Unsaid)
        {
            if (LastSaid.TryGetValue(file, out (Words? Passed, Words? Unread) last))
            {
                LastSaid[file] = (last.Passed, null);
            }
        }
    }

    /// <summary>A snapshot in the version this build writes, or null to leave it to the upgrading reader.</summary>
    public static T? Current<T>(string? path, ReadOnlyMemory<byte> bytes) where T : class, IStateDocument<T>, new()
    {
        T? read;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes, LenientJson.Document);
            JsonElement root = document.RootElement;
            if (JsonMembers.Number(root, "version") != T.Upgrades.Count)
            {
                return null;
            }
            read = root.Deserialize<T>(Options);
        }
        catch (Exception error) when (DoesNotRead(error))
        {
            return null;
        }
        if (read is not null && path is not null)
        {
            Passed(path, []);
        }
        return read;
    }

    /// <summary>A document's value read from its JSON, each of its own values whose kind its property cannot take (a hand
    /// edit's "16" where a number goes) passed over alone, its default standing, and said once for the file at
    /// <paramref name="path"/> (none for a document about to be written). What still does not read throws.</summary>
    [VerbatimWords("a state file read wrongly, set aside as .bad and named in the log")]
    public static T Read<T>(string? path, JsonObject document) where T : class, new()
    {
        List<Words> passed = [];
        T read;
        try
        {
            read = document.Deserialize<T>(Options) ?? throw new JsonException("it holds null");
        }
        catch (Exception error) when (DoesNotRead(error))
        {
            JsonObject kept = [];
            JsonTypeInfo shape = Options.GetTypeInfo(typeof(T));
            foreach ((string name, JsonNode? value) in document)
            {
                try
                {
                    _ = new JsonObject { [name] = value?.DeepClone() }.Deserialize<T>(Options);
                    kept[name] = value?.DeepClone();
                }
                catch (Exception wrong) when (DoesNotRead(wrong))
                {
                    Type? type = shape.Properties.FirstOrDefault(p => p.Name == name)?.PropertyType;
                    passed.Add(StateWords.PassedValue(Words.Verbatim(name), Words.Verbatim(Shown(value)), type is null ? StateWords.AnotherKind : KindOf(type)));
                }
            }
            if (passed.Count == 0)
            {
                throw;
            }
            read = kept.Deserialize<T>(Options) ?? throw new JsonException("it holds null");
        }
        if (path is not null)
        {
            Passed(path, passed);
        }
        return read;
    }

    /// <summary>A person's document with what another file gives of it over it, member by member, an object's entry by entry: one
    /// that does not read, or names a choice this build does not have, leaves the person's own of exactly that member or
    /// entry, said once for the file at <paramref name="path"/>.</summary>
    public static T Over<T>(string path, T persons, IEnumerable<KeyValuePair<string, JsonNode?>> given) where T : class, new()
    {
        JsonObject whole = (JsonObject)JsonSerializer.SerializeToNode(persons, Options)!;
        JsonTypeInfo shape = Options.GetTypeInfo(typeof(T));
        List<Words> passed = [];
        foreach ((string member, JsonNode? value) in given)
        {
            if (whole[member] is not JsonObject own || value is not JsonObject entries)
            {
                JsonPropertyInfo? property = shape.Properties.FirstOrDefault(p => p.Name == member);
                if (value is null ? property is not { IsSetNullable: false } : Reads(new JsonObject { [member] = value.DeepClone() }))
                {
                    whole[member] = value?.DeepClone();
                }
                else
                {
                    Passes(member, value, property?.PropertyType);
                }
                continue;
            }
            foreach ((string entry, JsonNode? set) in entries)
            {
                if (Reads(new JsonObject { [member] = new JsonObject { [entry] = set?.DeepClone() } }))
                {
                    own[entry] = set?.DeepClone();
                }
                else
                {
                    Type holder = shape.Properties.First(p => p.Name == member).PropertyType;
                    Passes($"{member}.{entry}", set, Options.GetTypeInfo(holder) is { Kind: JsonTypeInfoKind.Dictionary, ElementType: { } each } ? each
                        : Options.GetTypeInfo(holder).Properties.FirstOrDefault(p => p.Name == entry)?.PropertyType);
                }
            }
        }
        Passed(path, passed, overPersons: true);
        return Read<T>(null, whole);

        static bool Reads(JsonObject one)
        {
            try
            {
                return one.Deserialize<T>(Strict) is not null;
            }
            catch (Exception wrong) when (DoesNotRead(wrong))
            {
                return false;
            }
        }

        void Passes(string name, JsonNode? value, Type? type) => passed.Add(StateWords.PassedValue(Words.Verbatim(name), Words.Verbatim(Shown(value)),
            type is null ? StateWords.AnotherKind : (Nullable.GetUnderlyingType(type) ?? type).IsEnum ? StateWords.KnownChoice : KindOf(type)));
    }

    /// <summary>A file's values passed over, logged and said when they differ from those said last: the defaults stand in their place, or
    /// where the file's lie <paramref name="overPersons"/>, the person's own.</summary>
    private static void Passed(string file, List<Words> passed, bool overPersons = false)
    {
        Words? said = null;
        if (passed.Count > 0)
        {
            (Words name, Words values) = (Words.Verbatim(Path.GetFileName(file)), passed.Skip(1).Aggregate(passed[0], Clauses.Then));
            said = overPersons ? StateWords.PassedOwnStands(name, values, passed.Count) : StateWords.Passed(name, values, passed.Count);
        }
        lock (Unsaid)
        {
            (Words? Passed, Words? Unread) last = LastSaid.GetValueOrDefault(file);
            if (last.Passed == said)
            {
                return;
            }
            LastSaid[file] = (said, last.Unread);
        }
        if (said is not null)
        {
            Log($"{file}: {said.English}");
            Tell(file, said, file);
        }
    }

    /// <summary>What was last said of each file's members a reader passed over as not its to set, by its path, under
    /// <see cref="Unsaid"/>: each said once, and again only once it changed.</summary>
    private static readonly Dictionary<string, Words?> RefusedSaid = new(StringComparer.Ordinal);

    /// <summary>A file's members a reader passed over as not the file's to set (a repository's setting only the person
    /// sets), each in its refusal's words, logged and said when they differ from those said last.</summary>
    public static void Refused(string file, IReadOnlyList<Words> refused)
    {
        Words? said = refused.Count == 0 ? null
            : StateWords.NotTheFiles(file: Words.Verbatim(Path.GetFileName(file)), refused: refused.Skip(1).Aggregate(refused[0], Clauses.Then));
        lock (Unsaid)
        {
            if (RefusedSaid.GetValueOrDefault(file) == said)
            {
                return;
            }
            RefusedSaid[file] = said;
        }
        if (said is not null)
        {
            Log($"{file}: {said.English}");
            Tell(file, said, file);
        }
    }

    /// <summary>Something for a window keeping its state where a file is to say, a click there showing <paramref name="kept"/>.</summary>
    public static void Tell(string file, Words said, string kept)
    {
        lock (Unsaid)
        {
            Unsaid.Add((Path.GetFullPath(file), said, kept));
        }
        NewsNow?.Invoke();
    }

    /// <summary>Why a file did not read in its reader's words, with the line where its text stopped reading when it says
    /// one (a value read from the parsed document has no line of the file's).</summary>
    public static Words Why(Exception error)
    {
        string words = error.Message;
        int place = words.IndexOf(" Path: ", StringComparison.Ordinal) is int path and >= 0 ? path : words.IndexOf(" LineNumber: ", StringComparison.Ordinal);
        if (place >= 0)
        {
            words = words[..place];
        }
        words = words.TrimEnd('.', ' ');
        return error is JsonException { LineNumber: long line, Path: null }
            ? StateWords.AtLine(Words.Verbatim(words), Words.Verbatim((line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))) : Words.Verbatim(words);
    }

    /// <summary>A value as the person wrote it, cut short past 40 characters.</summary>
    private static string Shown(JsonNode? value)
    {
        string written = value?.ToJsonString(Options) ?? "null";
        return TextCuts.To(written, 40);
    }

    /// <summary>The kind of value a property takes, as a person writing JSON names it.</summary>
    private static Words KindOf(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(bool) ? StateWords.TrueOrFalse
            : type == typeof(string) ? StateWords.Text
            : type.IsPrimitive || type == typeof(decimal) ? StateWords.Number
            : typeof(System.Collections.IDictionary).IsAssignableFrom(type) ? StateWords.Object
            : typeof(System.Collections.IEnumerable).IsAssignableFrom(type) ? StateWords.List
            : StateWords.Object;
    }

    /// <summary>Writes a document through a temporary file beside it, flushed to disk and moved over it, so a crash or
    /// a full disk leaves the old file whole; a symlink (settings.json kept in a dotfiles folder) is written through to
    /// its target, which keeps its permissions, rather than replaced by a file of its own. <paramref name="placing"/> is
    /// told the written file's stamp just before it is moved over the old one; <paramref name="unless"/>, asked last, leaves
    /// the old one as it is. Whether the file is written.</summary>
    public static bool Replace(string path, JsonObject document, Action<FileStamp>? placing = null, Func<bool>? unless = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string target = AtomicFile.Target(path);
        if (FileText.IsReadOnly(target))
        {
            // Made read-only to keep it as it is: logged as a write that failed, never moved over.
            throw new ReadOnlyFileException(path);
        }
        UnixFileMode? mode = !OperatingSystem.IsWindows() && File.Exists(target) ? File.GetUnixFileMode(target) : null;
        try
        {
            AtomicFile.Write(target, Encoding.UTF8.GetBytes(document.ToJsonString(Options) + "\n"), mode, AtomicFile.Temporary, (temporary, at) =>
            {
                if (placing is not null && FileStamp.Of(temporary) is { } written)
                {
                    placing(written);
                }
                if (unless?.Invoke() == true)
                {
                    throw new LeftAsItIs();
                }
                AtomicFile.Move(temporary, at);
            });
            return true;
        }
        catch (LeftAsItIs)
        {
            return false;
        }
    }

    /// <summary>A write given up at its last moment, its temporary file deleted as a failed one's is.</summary>
    private sealed class LeftAsItIs : Exception;

    /// <summary>The file's document, its version first, with each value this side changed since it last read or wrote
    /// the file (<paramref name="known"/>) taken from <paramref name="mine"/>, and every other as the file has it; a list
    /// among <paramref name="sets"/> (<see cref="IStateDocument{TSelf}.Sets"/>) merged as a set.</summary>
    public static JsonObject Merged(JsonObject disk, int version, string? known, string mine, IReadOnlyList<string> sets)
    {
        disk.Remove("version");
        JsonObject written = new() { ["version"] = version };
        MergeInto(written, disk, known is null ? [] : (JsonObject)JsonNode.Parse(known)!, (JsonObject)JsonNode.Parse(mine)!, Named(sets));
        return written;
    }

    /// <summary>A value with what changed between two others put over it, value by value: what a window changed from the
    /// value it had (its settings, its layout), over the value as it is now.</summary>
    public static T Merged<T>(T now, T from, T to) where T : class, IStateDocument<T>, new()
    {
        JsonObject merged = [];
        MergeInto(merged, Node(now), Node(from), Node(to), Named(T.Sets));
        return (merged.Deserialize<T>(Options) ?? new T()).Clamped();

        static JsonObject Node(T value) => (JsonObject)JsonSerializer.SerializeToNode(value, Options)!;
    }

    /// <summary>Properties' C# names as the document's JSON names them.</summary>
    private static HashSet<string> Named(IReadOnlyList<string> properties) =>
        [.. properties.Select(p => Options.PropertyNamingPolicy?.ConvertName(p) ?? p)];

    /// <summary>Merges one object's values: the document's own, whose lists among <paramref name="sets"/> merge as sets,
    /// or (with none) an object inside it. In an object inside the document (a dictionary: shortcuts, recent solutions),
    /// an entry this side has unchanged that the file no longer has was removed by another side, and stays removed.</summary>
    private static void MergeInto(JsonObject into, JsonObject disk, JsonObject before, JsonObject after, HashSet<string>? sets)
    {
        bool nested = sets is null;
        foreach ((string name, JsonNode? there) in disk)
        {
            if (after.TryGetPropertyValue(name, out JsonNode? now))
            {
                into[name] = !before.TryGetPropertyValue(name, out JsonNode? was) ? now?.DeepClone()
                    : sets?.Contains(name) == true ? MergeSet(there, was, now)
                    : MergeValue(there, was, now);
            }
            else if (!before.ContainsKey(name))
            {
                // A value this build does not know (a later build's), or one another Passenger added.
                into[name] = there?.DeepClone();
            }
        }
        foreach ((string name, JsonNode? now) in after)
        {
            if (!disk.ContainsKey(name) && !(nested && before.TryGetPropertyValue(name, out JsonNode? was) && JsonNode.DeepEquals(was, now)))
            {
                into[name] = now?.DeepClone();
            }
        }
    }

    private static JsonNode? MergeValue(JsonNode? there, JsonNode? was, JsonNode? now)
    {
        if (there is JsonObject thereObject && was is JsonObject wasObject && now is JsonObject nowObject)
        {
            JsonObject merged = [];
            MergeInto(merged, thereObject, wasObject, nowObject, sets: null);
            return merged;
        }
        return (JsonNode.DeepEquals(was, now) ? there : now)?.DeepClone();
    }

    /// <summary>A set's merge: the file's members in its order, less those this side took away, then those it added.</summary>
    private static JsonNode? MergeSet(JsonNode? there, JsonNode? was, JsonNode? now)
    {
        if (there is not JsonArray theirs || was is not JsonArray before || now is not JsonArray after)
        {
            return MergeValue(there, was, now);
        }
        JsonArray merged = [];
        foreach (JsonNode? member in theirs.Concat(after))
        {
            bool kept = Has(theirs, member) ? !Has(before, member) || Has(after, member) : !Has(before, member);
            if (kept && !Has(merged, member))
            {
                merged.Add(member?.DeepClone());
            }
        }
        return merged;

        static bool Has(JsonArray set, JsonNode? member) => set.Any(m => JsonNode.DeepEquals(m, member));
    }

    /// <summary>Enums by name; a name this build does not have (a later build's) reads as no value of the enum, which
    /// the document's Clamped puts back to its default, rather than failing the whole file.</summary>
    /// <param name="strict">Whether such a name fails the value instead, which another's then stands in for.</param>
    private sealed class EnumNames(bool strict) : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(typeof(EnumName<>).MakeGenericType(typeToConvert), [strict])!;
    }

    private sealed class EnumName<TEnum>(bool strict) : JsonConverter<TEnum> where TEnum : struct, Enum
    {
        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && Enum.TryParse(reader.GetString(), ignoreCase: true, out TEnum named) && Enum.IsDefined(named))
            {
                return named;
            }
            if (strict)
            {
                throw new JsonException();
            }
            reader.Skip();
            return (TEnum)Enum.ToObject(typeof(TEnum), -1);
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }
}
