using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Navigation;

/// <summary>Search Everywhere's Text group: the lines of the folder's files that hold the query, found as Find in Files
/// finds them over the whole solution (<see cref="FileSearch"/>), from <see cref="Least"/> columns on, a pause after the
/// last key (<see cref="TypingPauses.TextSearch"/>), each key giving up the search under way, its heading saying it
/// searches meanwhile; the first <see cref="Most"/> matches under the heading, which counts them as Find in Files does, a
/// "+" where it stopped there, then a row carrying the query on to Find in Files. A UI-thread object of its popup.</summary>
public sealed class TextGroup
{
    /// <summary>The fewest columns searched for, two wide characters among them (<see cref="WideCharacters.Cells"/>).</summary>
    public const int Least = 3;

    /// <summary>The most matches listed.</summary>
    public const int Most = 50;

    private readonly Func<SearchQuery, int, CancellationToken, Task<FilesFound>> search;
    private readonly Func<string, string?> projectOf;
    private readonly Debounce typing;
    private Func<string> query = () => string.Empty;
    private CancellationTokenSource? asking;

    /// <param name="search">The folder's files searched for a query as Find in Files searches the whole solution, stopping
    /// at the most matches given.</param>
    /// <param name="projectOf">The name of the project a file is in, by which a file is told apart from another of its name.</param>
    /// <param name="ligatures">Settings' Enable ligatures, which the lines matched follow.</param>
    public TextGroup(Func<SearchQuery, int, CancellationToken, Task<FilesFound>> search, Func<string, string?> projectOf, bool ligatures)
    {
        this.search = search;
        this.projectOf = projectOf;
        Ligatures = ligatures;
        typing = new Debounce(TypingPauses.TextSearch, SearchAsync);
    }

    /// <summary>Whether the lines matched are drawn with the code font's ligatures.</summary>
    public bool Ligatures { get; }

    /// <summary>The row carrying the query on to Find in Files, last in the group, with the keymap's keys for it.</summary>
    public SymbolRow OnToFindInFiles { get; } =
        new(string.Empty, NavigationWords.ShowAllInFindInFiles, ActionTips.Keys(AppActions.FindInFiles), SymbolRow.FindAllKind, string.Empty, default);

    /// <summary>The query the rows were found for, trimmed, and the rows: none below <see cref="Least"/> columns or where
    /// nothing matched, the heading alone saying it searches while it does, else the heading, the lines and the row on to
    /// Find in Files.</summary>
    public (string For, IReadOnlyList<SymbolRow> Rows)? Found { get; private set; }

    /// <summary>Rows were found for a query.</summary>
    public event EventHandler? Landed;

    /// <summary>Follows the popup's query from now on, the search under way given up at each key.</summary>
    public void Follow(Func<string> asked)
    {
        query = asked;
        Retyped();
    }

    /// <summary>The query changed: the search under way is given up, the heading says it searches while the next waits for
    /// a pause and runs.</summary>
    public void Retyped()
    {
        asking?.Cancel();
        string asked = query().Trim();
        Found = (asked, Searched(asked) ? [searching] : []);
        Landed?.Invoke(this, EventArgs.Empty);
        typing.Restart();
    }

    /// <summary>Whether a query is long enough to search the text for: <see cref="Least"/> columns, as drawn.</summary>
    private static bool Searched(string asked) => TextNavigation.ColumnAfter(asked, 0, 1) >= Least;

    /// <summary>The heading while the text is searched.</summary>
    private readonly SymbolRow searching = new(string.Empty, NavigationWords.TextGroup, NavigationWords.Searching, SymbolRow.GroupKind, string.Empty, default);

    /// <summary>Gives up the search under way, and any to come: the popup closed.</summary>
    public void Stop()
    {
        typing.Stop();
        asking?.Cancel();
    }

    private async Task SearchAsync()
    {
        asking?.Cancel();
        CancellationTokenSource mine = asking = new CancellationTokenSource();
        string asked = query().Trim();
        IReadOnlyList<SymbolRow> rows = [];
        if (Searched(asked))
        {
            try
            {
                // One more than the most: a list that holds the most and no more is no list cut short.
                FilesFound found = await search(new SearchQuery(asked), Most + 1, mine.Token);
                if (mine.IsCancellationRequested)
                {
                    return;
                }
                rows = Rows(found);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
        Found = (asked, rows);
        Landed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The heading counting what was found, the lines of the first <see cref="Most"/> matches, each its file told
    /// apart from another of its name, and the row on to Find in Files; none where nothing matched.</summary>
    private IReadOnlyList<SymbolRow> Rows(FilesFound found)
    {
        if (found.Matches.Count == 0)
        {
            return [];
        }
        FilesFound listed = found.Matches.Count > Most ? new FilesFound([.. found.Matches.Take(Most)], found.Stopped) { CutShort = true } : found;
        IReadOnlyList<SearchLine> lines = SearchLine.Of(listed.Matches);
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(lines.Select(line => line.Path), projectOf);
        List<SymbolRow> rows = [new SymbolRow(string.Empty, NavigationWords.TextGroup, listed.Said(Path.GetFileName), SymbolRow.GroupKind, string.Empty, default)];
        rows.AddRange(lines.Select(line => new SymbolRow(line.LineText, null, FilePlace.Of(line.Path, line.Line, apart), SymbolRow.TextKind, line.Path,
            new TextPosition(line.Line, line.First.Column)) { Matched = line }));
        rows.Add(OnToFindInFiles);
        return rows;
    }
}
