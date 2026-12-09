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
    /// by file in the index's order, at most <paramref name="most"/>, each with its line's text unless they are found only
    /// to be replaced (<paramref name="lines"/> false); a regex has <see cref="TextSearch.Apart"/> in each, and the files
    /// it ran too long in are named.</summary>
    public static Task<FilesFound> FindAsync(string root, IReadOnlyList<string> files, SearchPlace place, SearchQuery query,
        Editors.OpenTexts open, CancellationToken cancellation, int most = MostMatches, bool lines = true) => BackgroundWork.Run(() =>
    {
        List<SearchMatch> found = [];
        List<string> stopped = [];
        if (query.IsEmpty || Problem(query) is not null)
        {
            return FilesFound.None;
        }
        SearchPattern pattern = SearchPattern.For(query, TextSearch.Apart);
        MatchFilter? filter = MatchFilter.For(query);
        List<string> outside = [];
        List<string> generated = [];
        byte[] bytes = [];
        foreach ((string path, bool leadsOut) in place.Paths(root, files))
        {
            cancellation.ThrowIfCancellationRequested();
            // A preview's or a workbook's tab holds no text, so its file is searched as a closed one is, and passed over as binary.
            TextSnapshot? shown = open.Open(path);
            if (shown is null && filter is not null && !(ReadBytes(path, ref bytes) is int length && filter.MayMatch(bytes.AsSpan(0, length))))
            {
                // A closed file whose bytes hold no match is never read as text.
                continue;
            }
            SearchResult searched;
            if (shown is not null)
            {
                searched = TextSearch.FindAll(shown, pattern, most - found.Count);
                foreach (TextRange match in searched.Matches)
                {
                    TextPosition at = shown.GetPosition(match.Start);
                    int width = shown.GetLine(at.Line).Length;
                    found.Add(new SearchMatch(path, at.Line, at.Column, Math.Min(match.Length, Math.Max(0, width - at.Column)), lines ? shown.GetLineText(at.Line) : string.Empty));
                }
            }
            else if (Read(path) is { } text)
            {
                searched = TextSearch.FindAll(text, pattern, most - found.Count);
                AddMatches(found, path, text, searched.Matches, lines);
            }
            else
            {
                continue;
            }
            if (searched.Stopped)
            {
                stopped.Add(path);
            }
            if (leadsOut && searched.Matches.Count > 0)
            {
                outside.Add(path);
            }
            else if (searched.Matches.Count > 0 && place.Generated(path, root))
            {
                generated.Add(path);
            }
            if (found.Count >= most)
            {
                break;
            }
        }
        return new FilesFound(found, stopped) { Outside = outside, Generated = generated, CutShort = found.Count >= most };
    }, cancellation);

    /// <summary>A closed file's text as the editor reads it (<see cref="Editors.EditorArea.ReadText"/>); null for one that
    /// is binary (<see cref="FileText.LooksBinary"/>), too large or unreadable.</summary>
    private static string? Read(string path) => new FileInfo(path) is { Exists: true, Length: <= LargestFile } ? Editors.EditorArea.ReadText(path) : null;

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

    /// <summary>A closed file's bytes read into the search's buffer, grown as one needs, sharing writes and deletes as
    /// <see cref="FileText.Read"/> does: how many there are, or null for a file not there, too large or unreadable.</summary>
    private static int? ReadBytes(string path, ref byte[] buffer)
    {
        try
        {
            using SafeFileHandle file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long size = RandomAccess.GetLength(file);
            if (size > LargestFile)
            {
                return null;
            }
            if (buffer.Length < size)
            {
                buffer = new byte[Math.Max(size, Math.Min(LargestFile, buffer.Length * 2L))];
            }
            int read = 0;
            while (read < size)
            {
                int got = RandomAccess.Read(file, buffer.AsSpan(read, (int)size - read), read);
                if (got == 0)
                {
                    break;
                }
                read += got;
            }
            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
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
