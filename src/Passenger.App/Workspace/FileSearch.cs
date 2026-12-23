using System.Text;
using Microsoft.Win32.SafeHandles;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Workspace;

/// <summary>A match: the file, where it is (line and column from zero, its length), and its line's text (empty where it is
/// found only to be replaced, <see cref="FileSearch.FindAsync"/>).</summary>
public sealed record SearchMatch(string Path, int Line, int Column, int Length, string LineText)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>A line with matches, as Find in Files lists it: once, however many it holds, its matches in the line's
/// order, each of its file and line.</summary>
public sealed record SearchLine(IReadOnlyList<SearchMatch> Matches)
{
    public SearchMatch First => Matches[0];

    public string Path => First.Path;

    public int Line => First.Line;

    public string LineText => First.LineText;

    public string Name => First.Name;

    /// <summary>Its matches' stretches of the line, in its order, each a column and a length.</summary>
    public IReadOnlyList<TextRange> Places => [.. Matches.Select(m => new TextRange(m.Column, m.Length))];

    /// <summary>Matches as a search gives them, file by file in each file's order, gathered into their lines.</summary>
    public static IReadOnlyList<SearchLine> Of(IReadOnlyList<SearchMatch> matches)
    {
        List<SearchLine> lines = [];
        List<SearchMatch>? on = null;
        foreach (SearchMatch match in matches)
        {
            if (on is null || on[0].Line != match.Line || on[0].Path != match.Path)
            {
                on = [];
                lines.Add(new SearchLine(on));
            }
            on.Add(match);
        }
        return lines;
    }
}

/// <summary>What Find in Files found: the matches, and the files a regex ran too long in, whose search stopped there (the
/// matches found before the stop listed).</summary>
public sealed record FilesFound(IReadOnlyList<SearchMatch> Matches, IReadOnlyList<string> Stopped)
{
    public static readonly FilesFound None = new([], []);

    /// <summary>The files with matches that a link in the folder searched leads to outside it, which Replace leaves as they
    /// are (<see cref="SearchPlace.Paths"/>).</summary>
    public IReadOnlyList<string> Outside { get; init; } = [];

    /// <summary>The files with matches in a build's output (obj, bin) below the folder searched, generated code the next
    /// build writes again, which Replace leaves as they are (<see cref="SearchPlace.Generated"/>).</summary>
    public IReadOnlyList<string> Generated { get; init; } = [];

    /// <summary>The matches Replace in Files replaces: those in the files whose search ended, inside the folder searched and
    /// outside a build's output.</summary>
    public IReadOnlyList<SearchMatch> Replaceable => Stopped.Count == 0 && Outside.Count == 0 && Generated.Count == 0 ? Matches
        : [.. Matches.Where(m => !Stopped.Contains(m.Path) && !Outside.Contains(m.Path) && !Generated.Contains(m.Path))];

    /// <summary>The files Replace in Files leaves as they are whatever the replacement, each with why.</summary>
    public IEnumerable<(string Path, Words Why)> Unreplaceable =>
        Stopped.Select(path => (path, FileSearch.StoppedWhy)).Concat(Outside.Select(path => (path, FileSearch.OutsideWhy)))
            .Concat(Generated.Select(path => (path, FileSearch.GeneratedWhy)));

    /// <summary>Where the search stopped, each file named as <paramref name="name"/> gives it; null when it stopped nowhere.</summary>
    public Words? StoppedIn(Func<string, string> name) =>
        Stopped.Count == 0 ? null : Refusals.RegexStoppedIn(Words.Verbatim(string.Join(", ", Stopped.Select(name))));

    /// <summary>Whether the search stopped at the most matches it was asked for: the file it stopped in may hold more, and
    /// the files after it were not searched.</summary>
    public bool CutShort { get; init; }

    /// <summary>What the search read of the files to find them.</summary>
    public FileSearch.SearchWork Work { get; init; }

    /// <summary>How many matches it found, a thousand and more where it stopped at the most (<see cref="CutShort"/>).</summary>
    public Words Counted => CutShort ? Navigation.NavigationWords.MostMatches(Matches.Count) : Navigation.NavigationWords.Matches(Matches.Count);

    /// <summary>The files whose matches are listed in part: those a regex stopped in, and the one the most matches did.</summary>
    public IReadOnlyCollection<string> InPart => CutShort && Matches.Count > 0 ? [.. Stopped, Matches[^1].Path] : Stopped;

    /// <summary>What the search found, as Find in Files says it wherever it lists the matches: how many in how many files
    /// (<see cref="Counted"/>), and where a regex stopped, each file named as <paramref name="name"/> gives it.</summary>
    public Words Said(Func<string, string> name)
    {
        Words said = Matches.Count == 0 ? Navigation.NavigationWords.NothingFound
            : Navigation.NavigationWords.FoundIn(Counted, Matches.Select(m => m.Path).Distinct().Count());
        return StoppedIn(name) is { } stopped ? Navigation.NavigationWords.FoundStopped(said, stopped) : said;
    }
}

/// <summary>What Replace in Files did beyond the matches: the files written as UTF-8 since their encoding could not hold
/// the replacement, and those left as they were since the system refused the write (read-only, access denied, held),
/// each with why.</summary>
public sealed record FilesReplaced(IReadOnlyList<Words> Converted, IReadOnlyList<(string Path, Words Why)> Refused)
{
    /// <summary>What a replace is named as one command of Undo and one change set of Local History.</summary>
    public static Words Title(SearchQuery query, string replacement) => WorkspaceWords.ReplaceTitle(Words.Verbatim(query.Text), Words.Verbatim(replacement));

    /// <summary>The change set Local History keeps the replace's writes in, which a save of what it changed in the open
    /// files joins when made within its <see cref="History.LocalHistory.Activity.Own"/>; null without a history.</summary>
    public History.LocalHistory.Activity? Named { get; init; }

    /// <summary>The matches in files that were replaced, the refused files' left out.</summary>
    public IReadOnlyList<SearchMatch> Replaced(IEnumerable<SearchMatch> matches) => [.. matches.Where(m => !Refused.Any(r => r.Path == m.Path))];

    /// <summary>How many matches in how many files, as the window and an agent are told.</summary>
    public static Words Said(IReadOnlyCollection<SearchMatch> matches) =>
        WorkspaceWords.MatchesInFiles(matches.Count, matches.Select(m => m.Path).Distinct().Count());

    /// <summary>The refused files, each named as <paramref name="name"/> gives it with why; null when none was.</summary>
    public Words? NotReplaced(Func<string, string> name) => Listed(Refused, name) is { } listed ? WorkspaceWords.NotReplaced(listed) : null;

    /// <summary>Files left as they were, each named as <paramref name="name"/> gives it with why; null for none.</summary>
    public static Words? Listed(IEnumerable<(string Path, Words Why)> files, Func<string, string> name) =>
        files.Select(r => WorkspaceWords.FileWithWhy(Words.Verbatim(name(r.Path)), r.Why)).ToList() is { Count: > 0 } listed ? listed.Aggregate(Clauses.Beside) : null;
}

/// <summary>Find in Files over the open folder's files, matching as the editor's Find bar does (the same query and
/// options): every text file the index has (build output and version control left out), or those a scope and a file
/// mask leave, an open file as the editor has it, unsaved changes and all; binary and very large files passed over.
/// Replace All changes an open file as an edit (so it undoes) and writes a closed one in its own encoding.</summary>
public static class FileSearch
{
    /// <summary>The most matches listed.</summary>
    public const int MostMatches = TextSearch.MaxMatches;

    private const long LargestFile = 4 * 1024 * 1024;

    /// <summary>What is wrong with a query (a regex that does not read), or null.</summary>
    public static string? Problem(SearchQuery query)
    {
        if (query.IsEmpty)
        {
            return null;
        }
        try
        {
            _ = SearchPattern.For(query, TextSearch.Apart);
            return null;
        }
        catch (ArgumentException error)
        {
            return error.Message;
        }
    }

    /// <summary>The matches in the files of a place (every file the index has, or those a scope and a mask leave), file
    /// by file in the index's order, at most <paramref name="most"/>, each with its line's text unless found only to be
    /// replaced (<paramref name="lines"/> false); a regex has <see cref="TextSearch.Apart"/> in each, the files it ran too
    /// long in named. Files are read by twice as many workers as processors, a file's matches told to <paramref name="came"/>
    /// (on a worker's thread, in turn) once every file before it is searched, so a list fills in its final order.</summary>
    public static Task<FilesFound> FindAsync(string root, IReadOnlyList<string> files, SearchPlace place, SearchQuery query,
        Editors.OpenTexts open, CancellationToken cancellation, int most = MostMatches, bool lines = true, Action<IReadOnlyList<SearchMatch>>? came = null) =>
        BackgroundWork.Run(() =>
        {
            if (query.IsEmpty || Problem(query) is not null)
            {
                return FilesFound.None;
            }
            SearchPattern pattern = SearchPattern.For(query, TextSearch.Apart);
            MatchFilter? filter = MatchFilter.For(query);
            FileSummaries.Kept.Searching();
            List<(string Path, string? Within, bool PassedOver)> listed = place.Listing(root, files, cancellation);
            InOrder found = new(listed.Count, most, came);
            // Twice the processors, as a worker spends much of each file waiting on the system to open and read it.
            int workers = Math.Min(2 * Environment.ProcessorCount, listed.Count);
            void Work(int _)
            {
                Reader reader = new(new FileBytesSearch(pattern, filter), filter, most, lines, cancellation);
                try
                {
                    for (int next = found.Next(cancellation); next >= 0; next = found.Next(cancellation))
                    {
                        (string path, bool outside) = SearchPlace.Resolve(listed[next], root);
                        found.Done(next, path, outside, reader.Search(path, open, pattern, summed: !listed[next].PassedOver));
                    }
                }
                finally
                {
                    reader.GiveBack();
                }
                found.Add(reader.Work);
            }
            if (workers > 1)
            {
                ApartScheduler.ForEach("Passenger file search", [.. Enumerable.Range(0, workers)], 0, cancellation, Work);
            }
            else
            {
                Work(0);
            }
            cancellation.ThrowIfCancellationRequested();
            return found.Result(place, root);
        }, cancellation);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ManualResetEventSlim> held = new(PathNames.Comparer);

    /// <summary>For a test, in place of a file slow to read: a search waits before it reads a file of this path, until the
    /// hold is disposed or the search is stopped.</summary>
    public static IDisposable HoldBefore(string path)
    {
        ManualResetEventSlim hold = new(false);
        held[path] = hold;
        return new Held(path, hold);
    }

    private sealed class Held(string path, ManualResetEventSlim hold) : IDisposable
    {
        public void Dispose()
        {
            held.TryRemove(path, out _);
            hold.Set();
        }
    }

    /// <summary>What a search read of the files: how many it read, their bytes, how many it read as text, and how many it
    /// passed over unread, their summaries saying they hold no match (<see cref="FileSummaries"/>).</summary>
    public readonly record struct SearchWork(int Read, long Bytes, int Decoded, int Passed = 0)
    {
        public static SearchWork operator +(SearchWork a, SearchWork b) => new(a.Read + b.Read, a.Bytes + b.Bytes, a.Decoded + b.Decoded, a.Passed + b.Passed);
    }

    /// <summary>One file's search: its matches (null for none, as most files hold), and whether a regex ran too long there.</summary>
    private readonly record struct Searched(List<SearchMatch>? Matches, bool Stopped)
    {
        public static readonly Searched Nothing = new(null, false);
    }

    /// <summary>One worker's reading: its buffer of bytes and its look at them, kept from file to file, and what it read.</summary>
    private sealed class Reader(FileBytesSearch bytes, MatchFilter? filter, int most, bool lines, CancellationToken cancellation)
    {
        /// <summary>What most files fit in, the worker's own; a larger file is read into one lent for it alone.</summary>
        private readonly byte[] buffer = Spare.Lend(64 * 1024);
        private byte[]? larger;
        private int read;
        private long size;
        private int passed;

        public SearchWork Work => new(read, size, bytes.Decoded, passed);

        /// <summary>Its buffer kept for the next search's workers.</summary>
        public void GiveBack() => Spare.Keep(buffer);

        /// <summary>A file's matches: an open one's as the editor has it, else those of its bytes, read once, or none for one
        /// its summary passes over; <paramref name="summed"/> false for a file no summary is kept or asked of.</summary>
        public Searched Search(string path, Editors.OpenTexts open, SearchPattern pattern, bool summed)
        {
            if (!held.IsEmpty && held.TryGetValue(path, out ManualResetEventSlim? hold) && !Waited(hold))
            {
                return Searched.Nothing;
            }
            // A preview's or a workbook's tab holds no text, so its file is searched as a closed one is, and passed over as binary.
            if (open.Open(path) is { } shown)
            {
                SearchResult found = TextSearch.FindAll(shown, pattern, most);
                List<SearchMatch>? matches = found.Matches.Count == 0 ? null : new(found.Matches.Count);
                foreach (TextRange match in found.Matches)
                {
                    TextPosition at = shown.GetPosition(match.Start);
                    int width = shown.GetLine(at.Line).Length;
                    matches!.Add(new SearchMatch(path, at.Line, at.Column, Math.Min(match.Length, Math.Max(0, width - at.Column)), lines ? shown.GetLineText(at.Line) : string.Empty));
                }
                return new Searched(matches, found.Stopped);
            }
            if (summed && Unchanged(path, binaryOnly: filter is not { AsksSummaries: true }) is { } summary && !MatchFilter.MayHold(filter, summary))
            {
                passed++;
                return Searched.Nothing;
            }
            try
            {
                if (Bytes(path, summed) is not { } file || bytes.Search(file.Span, () => EditorConfig.For(path).Charset, most) is not { } text)
                {
                    return Searched.Nothing;
                }
                List<SearchMatch>? each = text.Found.Matches.Count == 0 ? null : new(text.Found.Matches.Count);
                if (each is not null)
                {
                    AddMatches(each, path, text.Text, text.Found.Matches, lines);
                }
                return new Searched(each, text.Found.Stopped);
            }
            finally
            {
                if (larger is not null)
                {
                    Spare.Keep(larger);
                    larger = null;
                }
            }
        }

        /// <summary>The summary kept of a closed file as it stands, its stamp asked of the system only where one is kept (and,
        /// <paramref name="binaryOnly"/>, for a query whose runs no summary can answer, only where it says the file is
        /// binary); null where none is, it was written since, or a save of it is still landing.</summary>
        private static FileSummary? Unchanged(string path, bool binaryOnly)
        {
            if (!(binaryOnly ? FileSummaries.Kept.KnowsBinary(path) : FileSummaries.Kept.Knows(path)) || FileText.Landed(path) is not null)
            {
                return null;
            }
            return FileStamp.Of(path) is { } stamp ? FileSummaries.Kept.Of(path, stamp) : null;
        }

        /// <summary>Whether a test's hold on a file let go before the search was stopped.</summary>
        private bool Waited(ManualResetEventSlim hold)
        {
            try
            {
                hold.Wait(cancellation);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        /// <summary>A closed file's bytes as the editor reads them (<see cref="FileText.Read"/>): those of a save still
        /// landing, else the disk's, read into the buffer, or one lent where it is too small, sharing writes and deletes,
        /// and, <paramref name="summed"/>, summed up for the next search where one would be kept of it as it stands (its
        /// stamp taken before its bytes are read, so a write meanwhile has it read again); null for a file not there, too
        /// large or unreadable.</summary>
        private ReadOnlyMemory<byte>? Bytes(string path, bool summed)
        {
            try
            {
                if (FileText.Landed(path) is not null)
                {
                    byte[] landing = FileText.Read(path);
                    return landing.Length > LargestFile ? null : Counted(landing, landing.Length);
                }
                using SafeFileHandle file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = RandomAccess.GetLength(file);
                if (length > LargestFile)
                {
                    return null;
                }
                FileStamp stamp = new(length, File.GetLastWriteTimeUtc(file));
                byte[] into = length <= buffer.Length ? buffer : larger = Spare.Lend((int)length);
                int at = 0;
                while (at < length)
                {
                    int got = RandomAccess.Read(file, into.AsSpan(at, (int)length - at), at);
                    if (got == 0)
                    {
                        break;
                    }
                    at += got;
                }
                if (summed && FileSummaries.Kept.Wants(path, stamp))
                {
                    FileSummaries.Kept.Keep(path, stamp, FileSummary.Of(into.AsSpan(0, at)));
                }
                return Counted(into, at);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        private ReadOnlyMemory<byte> Counted(byte[] bytes, int length)
        {
            read++;
            size += length;
            return bytes.AsMemory(0, length);
        }
    }

    /// <summary>The buffers the workers of a search read files into, kept for the next search's while they hold no more than
    /// <see cref="Most"/> bytes in all, so a search of a folder of large files makes none anew, as each key typed searches.</summary>
    private static class Spare
    {
        private const long Most = 16 * 1024 * 1024;
        private static readonly List<byte[]> kept = [];
        private static long held;

        /// <summary>The smallest buffer kept that holds this many bytes, else one made for them.</summary>
        public static byte[] Lend(int size)
        {
            lock (kept)
            {
                int best = -1;
                for (int i = 0; i < kept.Count; i++)
                {
                    if (kept[i].Length >= size && (best < 0 || kept[i].Length < kept[best].Length))
                    {
                        best = i;
                    }
                }
                if (best >= 0)
                {
                    byte[] buffer = kept[best];
                    kept[best] = kept[^1];
                    kept.RemoveAt(kept.Count - 1);
                    held -= buffer.Length;
                    return buffer;
                }
            }
            return new byte[size];
        }

        public static void Keep(byte[] buffer)
        {
            lock (kept)
            {
                if (held + buffer.Length <= Most)
                {
                    kept.Add(buffer);
                    held += buffer.Length;
                }
            }
        }
    }

    /// <summary>The files' searches gathered in the files' order as they end, in any order: a file's matches are taken once
    /// every file before it is, the first time its path is listed, until the most are taken, the files past them then left
    /// unread; each file's matches told to the one listening as they are taken.</summary>
    private sealed class InOrder(int count, int most, Action<IReadOnlyList<SearchMatch>>? came)
    {
        private readonly Lock gate = new();
        private readonly (string? Path, bool Outside, Searched Found)[] ended = new (string?, bool, Searched)[count];
        private readonly HashSet<string> seen = new(StringComparer.Ordinal);
        private readonly List<SearchMatch> found = [];
        private readonly List<string> stopped = [];
        private readonly List<(string Path, bool Outside)> matched = [];
        private SearchWork work;
        private int next = -1;
        private int taken;
        private volatile bool full;

        /// <summary>The next file to search, in the files' order; -1 once there is none, the most are taken, or it is stopped.</summary>
        public int Next(CancellationToken cancellation)
        {
            if (full || cancellation.IsCancellationRequested)
            {
                return -1;
            }
            int file = Interlocked.Increment(ref next);
            return file < count ? file : -1;
        }

        /// <summary>A file's search ended: it and every file after it that has ended taken, while all before them are.</summary>
        public void Done(int file, string path, bool outside, Searched searched)
        {
            lock (gate)
            {
                ended[file] = (path, outside, searched);
                int from = found.Count;
                while (taken < count && !full && ended[taken].Path is { } each)
                {
                    Take(each, ended[taken].Outside, ended[taken].Found);
                    ended[taken] = default;
                    taken++;
                }
                if (came is not null && found.Count > from)
                {
                    came(found[from..]);
                }
            }
        }

        /// <summary>What a worker read, once it has read its last file.</summary>
        public void Add(SearchWork read)
        {
            lock (gate)
            {
                work += read;
            }
        }

        private void Take(string path, bool outside, Searched searched)
        {
            if (!seen.Add(path))
            {
                return;
            }
            List<SearchMatch> matches = searched.Matches ?? [];
            int room = most - found.Count;
            if (matches.Count > room)
            {
                // Found with no more than the room left, the search would have ended at its limit before running too long.
                found.AddRange(matches.Take(room));
                full = true;
            }
            else
            {
                found.AddRange(matches);
                full = found.Count >= most;
                if (searched.Stopped)
                {
                    stopped.Add(path);
                }
            }
            if (matches.Count > 0)
            {
                matched.Add((path, outside));
            }
        }

        public FilesFound Result(SearchPlace place, string root)
        {
            lock (gate)
            {
                return new FilesFound(found, stopped)
                {
                    Outside = [.. matched.Where(m => m.Outside).Select(m => m.Path)],
                    Generated = [.. matched.Where(m => !m.Outside && place.Generated(m.Path, root)).Select(m => m.Path)],
                    CutShort = found.Count >= most,
                    Work = work,
                };
            }
        }
    }

    /// <summary>Adds the matches in a closed file's text, each on its line as the editor's lines are read (to a '\n', a
    /// '\r' before it the break's), its column at most the line's length, with that line's text given <paramref name="lines"/>;
    /// the lines are walked once, in the matches' order.</summary>
    private static void AddMatches(List<SearchMatch> found, string path, string text, IReadOnlyList<TextRange> matches, bool lines)
    {
        int line = 0;
        int start = 0;
        int next = text.IndexOf('\n', StringComparison.Ordinal) + 1;
        string? shown = null;
        foreach (TextRange match in matches)
        {
            while (next > 0 && next <= match.Start)
            {
                line++;
                start = next;
                next = text.IndexOf('\n', start) + 1;
                shown = null;
            }
            int end = next == 0 ? text.Length : next - 1 > start && text[next - 2] == '\r' ? next - 2 : next - 1;
            shown ??= lines ? text[start..end] : string.Empty;
            int column = Math.Min(match.Start - start, end - start);
            found.Add(new SearchMatch(path, line, column, Math.Min(match.Length, Math.Max(0, end - start - column)), shown));
        }
    }

    /// <summary>What replacing a query's matches in one file comes to, worked out off the UI thread: an open file's edits
    /// of the text searched, or a closed file as read and its text replaced, with its length and last write time as it was
    /// read; or why it is left as it was.</summary>
    public sealed record Replacing(string Path, TextSnapshot? Searched, IReadOnlyList<TextEdit> Edits, FileText? Closed, string? After, Words? Why)
    {
        public FileStamp? Read { get; init; }
    }

    /// <summary>Replaces every match in a file, an open one's text as the editor has it (<paramref name="open"/>), else
    /// its own read from disk, a regex's groups ($1, ${name}) filled in from each match as the Find bar's Replace fills
    /// them; a file whose search a regex ran too long in is left, never replaced in part, as is one whose replaced text
    /// would be too long.</summary>
    public static Replacing Plan(string path, TextSnapshot? open, SearchPattern pattern, string replacement)
    {
        if (open is not null)
        {
            SearchResult found = TextSearch.FindAll(open, pattern, int.MaxValue);
            Words? why = Unreplaced(found, replacement);
            return new Replacing(path, open, why is null ? found.Replacements(replacement) : [], null, null, why);
        }
        try
        {
            // Taken before the read: a write as it reads moves it.
            FileStamp? read = FileStamp.Of(path);
            if (FileText.Load(path) is not { } file)
            {
                return new Replacing(path, null, [], null, null, null);
            }
            SearchResult found = TextSearch.FindAll(file.Text, pattern, int.MaxValue);
            return Unreplaced(found, replacement) is { } why ? new Replacing(path, null, [], null, null, why)
                : new Replacing(path, null, [], file, Applied(file.Text, found.Replacements(replacement)), null) { Read = read };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Replacing(path, null, [], null, null, Refusal(error));
        }
    }

    /// <summary>A closed file's replace as written, off the UI thread: its texts before and after, kept as the replace's Undo
    /// keeps them, and the save's word of a text written as UTF-8 that its encoding could not hold; or why it was left as it
    /// was.</summary>
    public sealed record Written(string Path, TextSnapshot? Before, TextSnapshot? After, Words? Converted, Words? Refused);

    /// <summary>Writes a closed file's replaced text in its own encoding, off the UI thread: null when the replace leaves its
    /// text as it was; left as it is, with why, when it was written since it was read.</summary>
    public static Written? Write(Replacing plan)
    {
        if (plan is not { Closed: { } file, After: { } after } || after == file.Text)
        {
            return null;
        }
        try
        {
            if (FileStamp.Of(plan.Path) != plan.Read)
            {
                return new Written(plan.Path, null, null, null, ChangedWhy);
            }
            Words? converted = FileText.SaveOver(plan.Path, file, after).Converted;
            return new Written(plan.Path, TextSnapshot.From(file.Text), TextSnapshot.From(after), converted, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Written(plan.Path, null, null, null, Refusal(error));
        }
    }

    /// <summary>Why a file's matches are left as they were: a regex ran too long there, or replacing them would make its
    /// text too long (<see cref="Refusals.TooLongReplaced"/>); null when they are replaced.</summary>
    private static Words? Unreplaced(SearchResult found, string replacement) =>
        found.Stopped ? StoppedWhy : Refusals.TooLongReplaced(found, replacement);

    /// <summary>Why a file the system would not let be read or written is left as it was.</summary>
    public static Words Refusal(Exception error) => error switch
    {
        ReadOnlyFileException => ReadOnlyWhy,
        UnauthorizedAccessException => WorkspaceWords.AccessDenied,
        FileNotFoundException or DirectoryNotFoundException => WorkspaceWords.FileGone,
        _ => RefusedException.Of(error),
    };

    /// <summary>Why a file written since it was searched is left as it was.</summary>
    public static Words ChangedWhy => WorkspaceWords.EditedWhileSearched;

    /// <summary>Why a read-only file is left as it was: one marked so on disk, or one the editor shows read-only, by where it
    /// lies or in its tab (a package's names its package, <see cref="ReadOnlyFiles.Why"/>).</summary>
    public static Words ReadOnlyWhy => WorkspaceWords.ReadOnlyWhy;

    /// <summary>Why a file a regex ran too long in is left as it was.</summary>
    public static Words StoppedWhy => TextSearch.RegexStopped;

    /// <summary>Why a file outside the folder searched, which a link inside it leads to, is left as it was.</summary>
    public static Words OutsideWhy => WorkspaceWords.OutsideFolder;

    /// <summary>Why a file in a build's output (obj, bin) is left as it was: the next build writes it again.</summary>
    public static Words GeneratedWhy => Refusals.GeneratedByBuild;

    private static string Applied(string text, IReadOnlyList<TextEdit> edits)
    {
        if (edits.Count == 0)
        {
            return text;
        }
        StringBuilder replaced = new(text.Length);
        int at = 0;
        foreach (TextEdit edit in edits)
        {
            replaced.Append(text, at, edit.Start - at);
            replaced.Append(edit.Text);
            at = edit.End;
        }
        replaced.Append(text, at, text.Length - at);
        return replaced.ToString();
    }
}
