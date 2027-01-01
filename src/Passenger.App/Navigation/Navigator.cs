using System.Globalization;
using Avalonia.Threading;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Navigation;

/// <summary>How a person opened a file: whole (the Explorer, Go to File, the system), or at a place in it (a declaration,
/// a usage, a search's hit, a debugger's stop), which a Windows Forms form's file shows its design or its code by.</summary>
public enum OpenedAs { Whole, AtPlace }

/// <summary>What a window lends its navigation: its editors, its session (whose <see cref="NavigationHistory"/>,
/// index, recent files and language server it goes by), its popups and status bar, opening a file in it as a person opened
/// it, a file's text as the editor or the disk has it, and its Go to Declaration.</summary>
public sealed record NavigatorParts(
    EditorArea Editors,
    Func<ProjectSession> Session,
    PopupHost Popups,
    StatusBar Status,
    Func<string, OpenedAs, TextPosition?, Words?> OpenFile,
    Func<string, TextSnapshot?> TextOf)
{
    /// <summary>Go to Declaration from the active editor's caret.</summary>
    public Action? Declare { get; init; }

    /// <summary>The folder's files searched for a query as Find in Files searches the whole solution, stopping at the most
    /// matches given: Search Everywhere's Text group.</summary>
    public Func<SearchQuery, int, CancellationToken, Task<FilesFound>>? SearchText { get; init; }

    /// <summary>Find in Files opened on a query, over the whole solution as Search Everywhere searched it.</summary>
    public Action<string>? FindInFiles { get; init; }

    /// <summary>Settings' Enable ligatures, which code shown in a popup follows.</summary>
    public Func<bool>? Ligatures { get; init; }
}

/// <summary>Getting about the code: going to a file and position remembered for Back and Forward, Last and Next Edit
/// Location, Recent Locations with their lines of code, and the Go to popups (File, Symbol, Everything, Line:Column,
/// File Structure). The places are the open folder's (its session's navigation history): a file left for another,
/// however that one came to be shown, goes behind for Back, and one closed only visited; a place is edited as its file
/// is typed in. A UI-thread object of the window.</summary>
public sealed class Navigator
{
    /// <summary>How many places Recent Locations lists.</summary>
    private const int RecentLocationsShown = 25;

    /// <summary>The lines Recent Locations shows either side of a place.</summary>
    private const int LinesAround = 2;

    private readonly NavigatorParts parts;
    private OpenDocument? shownLast;
    private bool editNoted;

    /// <summary>The split worked in, and whether it came to be so by the press or key now handled, before which the person was
    /// at another's caret, not at its own.</summary>
    private EditorGroup? shownIn;
    private bool splitCame;

    /// <summary>Whether a navigation or Back and Forward is showing a file, putting behind what it left itself.</summary>
    private bool navigating;

    /// <summary>Whether Recent Locations last showed only the places edited, which it opens on again.</summary>
    private bool recentEditedOnly;

    /// <summary>The lines of the files Go to Symbol's rows have named, read once while its popup is open, kept only where
    /// the server's are not the editor's (<see cref="ServerPlaces.Differing"/>); any thread.</summary>
    private System.Collections.Concurrent.ConcurrentDictionary<string, Lsp.ServerLines?> symbolFiles = new(StringComparer.Ordinal);

    public Navigator(NavigatorParts parts)
    {
        this.parts = parts;
        Editors.ActiveChanged += (_, _) =>
        {
            if (shownLast is { } left && left != Editors.Active && IsPlace(left))
            {
                HistoryPlace place = PlaceOf(left, left.Selections.Primary.Caret);
                if (navigating || Editors.Active is null || !Editors.HasTab(left))
                {
                    Places.Visited(place);
                }
                else
                {
                    Places.Switched(place);
                }
            }
            FollowSplit();
            shownLast = Editors.Active;
        };
        Editors.Opened += (_, document) => document.Text.Changed += (_, _) => NoteEdit(document);
    }

    private EditorArea Editors => parts.Editors;

    private ProjectSession Session => parts.Session();

    /// <summary>The open folder's places: those left, those edited, and where Back and Forward are.</summary>
    private NavigationHistory Places => Session.Navigation;

    /// <summary>Goes to a file and position (go to definition, a usage, a debugger's stop), remembering where it came from
    /// for Back, the view scrolled only as far as the position needs (<see cref="CodeEditor.GoTo(TextPosition)"/>).</summary>
    public void NavigateTo(string path, TextPosition position)
    {
        HistoryPlace? from = Here();
        Show(path, position);
        // Opened files are known by their canonical path: the one given may run through a symlink, but for a share's, still to come.
        if (Editors.Active is { } active && (active.Path == path || !ShareFiles.Is(path) && active.Path == PathNames.Canonical(path)))
        {
            Editors.GoTo(position);
            if (from is not null && Here() is { } to && (!to.SameTab(from) || to.Line != from.Line))
            {
                Places.Left(from);
            }
        }
    }

    /// <summary>Another split worked in than before: one of the same file leaves the other's caret behind, as a file left for
    /// another does, where what brought the person here (a click, once it has placed the caret) put them far from it.</summary>
    private void FollowSplit()
    {
        EditorGroup now = Editors.ActiveGroup;
        if (shownIn == now)
        {
            return;
        }
        HistoryPlace? left = !navigating && shownIn is { } other && Editors.ActiveFile is { } file && file == shownLast && other.Has(file)
            ? PlaceOf(file, other.SelectionsOf(file).Primary.Caret) : null;
        shownIn = now;
        splitCame = true;
        UiThread.Post(() =>
        {
            splitCame = false;
            if (left is not null && Here() is { } to && to.SameTab(left) && Math.Abs(to.Line - left.Line) > CodeEditor.FarLines)
            {
                Places.Switched(left);
            }
        });
    }

    /// <summary>A jump of the caret in the file shown (<see cref="CodeEditor.Jumped"/>: Go to Line, Vim mode's G, a click far
    /// off, a step of Find): the place it left goes behind for Back where the jump changed the line, but for the caret of a
    /// split the same click came to, where the person wasn't.</summary>
    public void Jumped(int from)
    {
        if (!splitCame && Editors.ActiveFile is { } active && Here() is { } to)
        {
            HistoryPlace left = PlaceOf(active, from);
            if (left.Line != to.Line)
            {
                Places.Left(left);
            }
        }
    }

    /// <summary>The caret's place in the file shown, as the navigation history keeps it: a diff's tab's in its file's side.</summary>
    private HistoryPlace? Here() => Editors.Active is { } active && IsPlace(active) ? PlaceOf(active, Editors.CodeEditor.Selections.Primary.Caret) : null;

    /// <summary>Whether a tab is a place the history keeps: a file's, or a diff's in its file's side; another tab of no file
    /// (a tool window's, a table's) is none.</summary>
    private static bool IsPlace(OpenDocument tab) => tab.Diff is not null || !tab.OfNoFile;

    /// <summary>A tab's place: a file's at a caret, a diff's at its file's side's caret, in that side's text.</summary>
    private static HistoryPlace PlaceOf(OpenDocument tab, int caret)
    {
        if (tab.Diff is { } diff)
        {
            TextSnapshot side = diff.Shown.File?.Text.Snapshot ?? diff.View?.Right.Document.Snapshot ?? tab.Text.Snapshot;
            int at = Math.Min(diff.Caret, side.Length);
            return new HistoryPlace(tab.Path, at, side.GetLineFromOffset(at)) { Diff = diff.Shown.Kept };
        }
        TextSnapshot text = tab.Text.Snapshot;
        int offset = Math.Min(caret, text.Length);
        return new HistoryPlace(tab.Path, offset, text.GetLineFromOffset(offset));
    }

    /// <summary>Whether a place's file is there to go to; a share's is taken to be, as its host is asked only once it opens.</summary>
    private bool Reachable(string path) => Editors.Documents.Any(d => d.Path == path) || ShareFiles.Is(path) || File.Exists(path);

    /// <summary>Whether a file is on a share and not open, so its text is not to be read here.</summary>
    private bool IsAway(string path) => Editors.Find(path) is null && ShareFiles.Is(path);

    /// <summary>Opens a file at a place in it for a navigation or Back and Forward, which keep the place it leaves themselves
    /// and put the caret there; one on a share, which comes later, goes to <paramref name="at"/> as it does.</summary>
    private void Show(string path, TextPosition at)
    {
        navigating = true;
        try
        {
            parts.OpenFile(path, OpenedAs.AtPlace, at);
        }
        finally
        {
            navigating = false;
        }
    }

    /// <summary>Back (a step of -1) or Forward (1): the caret goes to the place the history gives.</summary>
    public void StepHistory(int step)
    {
        HistoryPlace? here = Here();
        HistoryPlace? target = step < 0 ? Places.Back(here, Reachable) : Places.Forward(here, Reachable);
        if (target is null)
        {
            return;
        }
        if (target.Diff is { } diff)
        {
            ShowDiff(diff, target.Offset);
            return;
        }
        Show(target.Path, new TextPosition(target.Line, 0));
        if (Editors.Active is { } active && active.Path == target.Path)
        {
            Editors.CodeEditor.GoTo(active.Text.Snapshot.GetPosition(Math.Min(target.Offset, active.Text.Snapshot.Length)));
        }
    }

    /// <summary>Why Back (a step of -1) or Forward (1) cannot go now: no place that way.</summary>
    public Words? WhyNotStepHistory(int step) => Places.CanStep(step, Here(), Reachable) ? null : step < 0 ? Refusals.NoPlaceBefore : Refusals.NoPlaceAfter;

    /// <summary>Back or Forward to a diff's tab: shown again, or opened afresh where it has closed, its file's side's caret
    /// put back where it was.</summary>
    private void ShowDiff(Vcs.DiffContent diff, int offset)
    {
        navigating = true;
        try
        {
            Editors.ShowDiffAgain(diff);
        }
        finally
        {
            navigating = false;
        }
        if (Editors.Active is { Diff: { } tab } && tab.Shown.Key == diff.Key && tab.View is { } view)
        {
            view.Right.GoTo(view.Right.Document.Snapshot.GetPosition(Math.Min(offset, view.Right.Document.Snapshot.Length)));
        }
    }

    /// <summary>Why Last Edit Location (a step of -1) or Next Edit Location (1) cannot go now: no edit that way.</summary>
    public Words? WhyNotStepEdits(int step) => Places.CanStepEdits(step) ? null : step < 0 ? Refusals.NoEditBefore : Refusals.NoEditAfter;

    /// <summary>An edit to the file shown keeps the caret's place once the edit has put it there. A reload from disk,
    /// or what a save does to the text, leaves the file saved and keeps none.</summary>
    private void NoteEdit(OpenDocument document)
    {
        if (editNoted || Editors.Active != document)
        {
            return;
        }
        editNoted = true;
        Dispatcher.UIThread.Post(() =>
        {
            editNoted = false;
            if (Editors.Active == document && document.IsModified && Here() is { } here)
            {
                Places.Edited(here);
            }
        });
    }

    /// <summary>Last Edit Location (a step of -1) or Next Edit Location (1): the caret goes to the place edited before or
    /// after the one it went to last, Back coming back from there.</summary>
    public void StepEdits(int step)
    {
        if (Places.StepEdits(step, Here(), Reachable) is not { } place)
        {
            parts.Status.Text = (step < 0 ? Refusals.NoEditBefore : Refusals.NoEditAfter);
            return;
        }
        GoToPlace(place);
    }

    /// <summary>Goes to a place the history kept, by its offset in the file as it is now, remembered for Back.</summary>
    private void GoToPlace(HistoryPlace place)
    {
        if (IsAway(place.Path))
        {
            NavigateTo(place.Path, new TextPosition(place.Line, 0));
            return;
        }
        if (parts.TextOf(place.Path) is { } text)
        {
            NavigateTo(place.Path, text.GetPosition(Math.Min(place.Offset, text.Length)));
        }
    }

    /// <summary>Recent Locations: the places left and edited, each with its lines of code. Its own keys again while it
    /// is open turn Show edited only.</summary>
    public RecentLocationsPopup ShowRecentLocations()
    {
        if (parts.Popups.Open is RecentLocationsPopup open)
        {
            open.EditedOnly = !open.EditedOnly;
            return open;
        }
        Dictionary<string, (TextSnapshot Text, IHighlighter? Colours)> files = [];
        List<IDisposable> made = [];
        HistoryPlace? here = Here();
        NavigationHistory places = Places;
        RecentLocationsPopup popup = new(editedOnly => ToldApart([.. places.Recent(editedOnly, here).Select(place => Location(place, files, made)).OfType<RecentLocation>().Take(RecentLocationsShown)]),
            recentEditedOnly);
        popup.Forgot += (_, place) => places.Forget(place);
        popup.DetachedFromVisualTree += (_, _) =>
        {
            recentEditedOnly = popup.EditedOnly;
            foreach (IDisposable colours in made)
            {
                colours.Dispose();
            }
            made.Clear();
        };
        parts.Popups.Show(popup, row =>
        {
            if (row is not null)
            {
                GoToPlace(row.Place);
            }
        });
        return popup;
    }

    /// <summary>The places Recent Locations shows, each file told apart from another of its name among them, as every list of
    /// files tells one (<see cref="NamesApart"/>).</summary>
    private IReadOnlyList<RecentLocation> ToldApart(IReadOnlyList<RecentLocation> shown)
    {
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(shown.Select(p => p.Place.Path), Session.ProjectNameOf);
        return apart.Count == 0 ? shown : [.. shown.Select(p => apart.TryGetValue(p.Place.Path, out string? told) ? p with { Told = told } : p)];
    }

    /// <summary>A place as Recent Locations shows it: its line and those either side, coloured as the file is (an open
    /// file's own colours, or a parse of a closed one's text, made once for each file), and what it is in; null for a
    /// file that can no longer be read. One on a share is shown with no code, as its host may be away.</summary>
    private RecentLocation? Location(HistoryPlace place, Dictionary<string, (TextSnapshot Text, IHighlighter? Colours)> files, List<IDisposable> made)
    {
        if (IsAway(place.Path))
        {
            return new RecentLocation(place, Path.GetFileName(place.Path), null, place.Line, string.Empty, null);
        }
        OpenDocument? open = Editors.Find(place.Path);
        if (!files.TryGetValue(place.Path, out (TextSnapshot Text, IHighlighter? Colours) file))
        {
            if (open is not null)
            {
                file = (open.Text.Snapshot, open.Highlighter);
            }
            else if (parts.TextOf(place.Path) is { } read)
            {
                TextDocument closed = new(read.ToString());
                IHighlighter? colours = Languages.Highlighters.For(Languages.Language.ForPath(place.Path), closed, Editors.ParseOptions(place.Path));
                if (colours is IDisposable disposable)
                {
                    made.Add(disposable);
                }
                file = (closed.Snapshot, colours);
            }
            else
            {
                return null;
            }
            files[place.Path] = file;
        }
        TextSnapshot text = file.Text;
        int offset = Math.Min(place.Offset, text.Length);
        int line = text.GetLineFromOffset(offset);
        int first = Math.Max(0, line - LinesAround);
        int last = Math.Min(text.LineCount - 1, line + LinesAround);
        int start = text.GetLineStart(first);
        int end = text.GetLine(last).Start + text.GetLine(last).Length;
        string? member = open?.Syntax is { } syntax ? Declarations.PathAt(syntax.Current, offset) : null;
        return new RecentLocation(place with { Offset = offset, Line = line }, Path.GetFileName(place.Path), member, first, text.GetText(start, end - start),
            file.Colours is { } whole ? new FragmentColours(whole, text, start) : null);
    }

    /// <summary>Go to File: the folder's files by name, the recent ones before anything is typed.</summary>
    public void ShowGoToFile()
    {
        ProjectSession session = Session;
        if (session.Folder is null)
        {
            return;
        }
        GoToFilePopup popup = new(session.Index, session.Recent, Editors.ActiveFile?.Path, HeldBeside(session), SelectedWord());
        parts.Popups.Show(popup, hit =>
        {
            if (hit is not null && popup.At is { } at)
            {
                NavigateTo(hit.FullPath, at);
            }
            else if (hit is not null)
            {
                parts.OpenFile(hit.FullPath, OpenedAs.Whole, null);
            }
        });
    }

    /// <summary>The files the session's projects hold that the folder's walk passes over (<see cref="Passenger.Workspace.FolderWalk.HeldBeside"/>),
    /// as <see cref="PathNames.Shown"/> gives them from the folder, which Go to File offers beside the folder's own.</summary>
    private static IReadOnlyList<string> HeldBeside(ProjectSession session)
    {
        string root = session.Index.Root ?? session.Folder ?? string.Empty;
        return [.. Passenger.Workspace.FolderWalk.HeldBeside(session.Projects, root).Select(file => PathNames.Shown(file, root))];
    }

    /// <summary>Go to Symbol: the solution's types and members by name or CamelHumps, as the language server finds them.</summary>
    public void ShowGoToSymbol() => ShowSymbols(NavigationWords.GoToSymbol, NavigationWords.SymbolPlaceholder, SearchSymbols, () => NavigationWords.TypeAName);

    /// <summary>Go to Everything: the solution's symbols and the folder's files, ranked as one list, and after them the lines
    /// of the folder's text that hold what was typed (<see cref="TextGroup"/>).</summary>
    public void ShowGoToEverything() => ShowSymbols(NavigationWords.GoToEverything, NavigationWords.EverythingPlaceholder, SearchEverything,
        () => NavigationWords.NoRecentFiles, parts.SearchText is { } text ? new TextGroup(text, path => Editors.ProjectNameOf?.Invoke(path), parts.Ligatures?.Invoke() == true) : null);

    private void ShowSymbols(Words title, Words placeholder, Func<string, CancellationToken, Task<IReadOnlyList<SymbolRow>>> search, Func<Words>? nothingYet = null, TextGroup? text = null)
    {
        if (Session.Folder is null)
        {
            return;
        }
        symbolFiles = new(StringComparer.Ordinal);
        Workspace.FileIndex? files = text is null ? null : Session.Index;
        SymbolPopup popup = new(title, placeholder, search, SelectedWord(), nothingYet: nothingYet, text: text, without: () => files?.NotYetListed ?? SymbolsWithout());
        if (files is not null)
        {
            EventHandler walked = (_, _) => IdeErrors.Observe(popup.AgainAsync());
            popup.AttachedToVisualTree += (_, _) => files.Walked += walked;
            popup.DetachedFromVisualTree += (_, _) => files.Walked -= walked;
        }
        parts.Popups.Show(popup, row =>
        {
            if (row is { Kind: SymbolRow.FindAllKind })
            {
                parts.FindInFiles?.Invoke(popup.Query.Trim());
            }
            else if (row is { Matched: { } line })
            {
                GoToMatch(line.First);
            }
            else if (row is { Generated: { } uri, ServerPosition: { } made })
            {
                IdeErrors.Observe(GoToGeneratedAsync(uri, made));
            }
            else if (row is { OpensWhole: true })
            {
                parts.OpenFile(row.Path, OpenedAs.Whole, null);
            }
            else if (row is not null)
            {
                NavigateTo(row.Path, row.ServerPosition is { } at ? ServerPlaces.PositionOf(Editors, row.Path, at) : row.Position);
            }
        });
    }

    /// <summary>Goes to a match a search found, as Find in Files goes to one: to its place, remembered for Back, with the match
    /// selected.</summary>
    public void GoToMatch(SearchMatch match)
    {
        NavigateTo(match.Path, new TextPosition(match.Line, match.Column));
        if (Editors.Active?.FilePath == match.Path)
        {
            int at = Editors.CodeEditor.Document.Snapshot.GetOffset(new TextPosition(match.Line, match.Column));
            Editors.CodeEditor.Select(new TextRange(at, match.Length));
        }
    }

    /// <summary>Goes to a place in a source generator's document: a Razor file's C# to its place in the Razor file, another
    /// generator's to a read-only copy of its code (<see cref="GeneratedCode"/>).</summary>
    private async Task GoToGeneratedAsync(string uri, Lsp.LspPosition at)
    {
        if (Session.CSharp is not { Session: { } server } csharp)
        {
            parts.Status.Text = Session.WhyNoCSharp;
            return;
        }
        Lsp.LspLocation asked = new(uri, new Lsp.LspRange(at, at));
        Lsp.LspLocation place = (await csharp.Generated.CopiedAsync(await server.WrittenAsync([asked])))[0];
        if (Lsp.DocumentUris.GeneratedName(place.Uri) is { } name)
        {
            parts.Status.Text = NavigationWords.NotReadFromServer(name);
            return;
        }
        string path = Lsp.DocumentUris.ToPath(place.Uri);
        NavigateTo(path, ServerPlaces.PositionOf(Editors, path, place.Range.Start));
    }

    /// <summary>What Go to File, Go to Symbol and Go to Everything start from: the editor's selection where it is one
    /// word, as a name is; null for any other, which names no symbol or file.</summary>
    private string? SelectedWord()
    {
        if (Editors.Active is null)
        {
            return null;
        }
        Selection primary = Editors.CodeEditor.Selections.Primary;
        TextSnapshot text = Editors.CodeEditor.Document.Snapshot;
        return primary.Length is > 0 and < 80 && Enumerable.Range(primary.Start, primary.Length).All(at => WordCharacters.IsWordAt(text, at))
            ? text.GetText(primary.Start, primary.Length) : null;
    }

    /// <summary>What a list of the solution's symbols goes without, said under it: all of them while the C# server is on
    /// its way or gone, else what a project declares that it met an error loading; null where nothing is
    /// missing.</summary>
    private Words? SymbolsWithout() => Session.CSharp is not { } csharp ? null
        : csharp.Session is not { IsLoaded: true } ? NavigationWords.ServerNotReady(csharp.State)
        : Session.FailedLoads is [(string project, string error), ..] ? Refusals.WithoutUnloadedDeclared(project, Words.Verbatim(error)) : null;

    private async Task<IReadOnlyList<SymbolRow>> SearchSymbols(string query, CancellationToken cancel) =>
        [.. (await RankedSymbols(query, cancel)).Select(found => found.Row)];

    /// <summary>The solution's symbols a query names, best first as every Go to list ranks (<see cref="GoToRank"/>), each with
    /// its rank and place: what a source generator declares of one the solution's own files declare too left out
    /// (<see cref="Lsp.WorkspaceSymbols.Kept"/>), what only a generator declares placed as it is gone to.</summary>
    private async Task<IReadOnlyList<(SymbolRow Row, GoToRank? Rank, GoToPlace Place)>> RankedSymbols(string query, CancellationToken cancel)
    {
        string asked = query.Trim();
        if (asked.Length == 0)
        {
            return [];
        }
        CSharpService? csharp = Session.CSharp;
        if (csharp?.Session is not { IsLoaded: true } server)
        {
            throw new Lsp.LanguageServerFailed(csharp is null ? Session.WhyNoCSharp : NavigationWords.ServerNotReady(csharp.State));
        }
        IReadOnlyList<Lsp.SymbolInformation> found = [.. await server.SymbolsAsync(asked, cancel), .. NamesIndexer(asked) ? await IndexersAsync(server, cancel) : []];
        string? root = Session.Folder;
        Passenger.App.Editors.OpenTexts open = Editors.Texts();
        System.Collections.Concurrent.ConcurrentDictionary<string, Lsp.ServerLines?> files = symbolFiles;
        IReadOnlyList<(Lsp.SymbolInformation Symbol, string? Path, TextPosition At, GoToRank? Rank)> ranked = await BackgroundWork.Run(() =>
            (IReadOnlyList<(Lsp.SymbolInformation, string?, TextPosition, GoToRank?)>)[.. GoToOrigins.Ordered(Lsp.WorkspaceSymbols.Kept(found), asked, root).Take(200)
                .Select(s => Placed(s.Symbol, s.Rank))], cancel);
        // Each file named as every list of places names it, told apart from another of its name among them.
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(ranked.Select(r => r.Path).OfType<string>(), path => Editors.ProjectNameOf?.Invoke(path));
        return [.. ranked.Select(r => (r.Path is { } path ? SymbolRowOf(r.Symbol, path, FilePlace.Of(path, r.At.Line, apart), r.At) : GeneratedRow(r.Symbol), r.Rank, GoToOrigins.PlaceOf(r.Symbol)))];

        // Where a symbol is, as the editor counts its file's lines; no path for one a source generator declares.
        (Lsp.SymbolInformation, string?, TextPosition, GoToRank?) Placed(Lsp.SymbolInformation symbol, GoToRank? rank)
        {
            if (Lsp.DocumentUris.GeneratedName(symbol.Location.Uri) is not null)
            {
                return (symbol, null, default, rank);
            }
            string path = Lsp.DocumentUris.ToPath(symbol.Location.Uri);
            Lsp.ServerLines? lines = open.Open(path) is { } text
                ? ServerPlaces.Differing(text)
                : files.GetOrAdd(path, at => ServerPlaces.Differing(ServerPlaces.Read(at)));
            return (symbol, path, ServerPlaces.PositionOf(lines, symbol.Location.Range.Start), rank);
        }
    }

    /// <summary>Whether a query names an indexer, by <c>this[</c> as C# writes it or Item, its metadata's name, which the
    /// server's search by name finds none by.</summary>
    private static bool NamesIndexer(string query) => query.StartsWith("this[", StringComparison.Ordinal) || query == "Item";

    /// <summary>The indexers the solution's own files declare, each by what it takes (<c>this[int]</c>).</summary>
    private static async Task<IEnumerable<Lsp.SymbolInformation>> IndexersAsync(Lsp.RoslynSession server, CancellationToken cancel) =>
        (await server.SymbolsNamedAsync("this[]", IndexersListed, cancel)).Symbols.Where(s => s is { Path: not null, At: not null }).Select(s =>
        {
            Lsp.LspPosition at = new(s.At!.Line, s.At.Character);
            return new Lsp.SymbolInformation(s.Shown[Math.Max(0, s.Shown.IndexOf("this[", StringComparison.Ordinal))..], Lsp.SymbolKind.Property,
                new Lsp.LspLocation(Lsp.DocumentUris.FromPath(s.Path!), new Lsp.LspRange(at, at)), s.Container);
        });

    /// <summary>How many indexers a query naming one lists at most.</summary>
    private const int IndexersListed = 100;

    /// <summary>The row of a symbol a source generator declares, placed in its generated document as it is gone to.</summary>
    private static SymbolRow GeneratedRow(Lsp.SymbolInformation symbol)
    {
        string made = Lsp.DocumentUris.GeneratedName(symbol.Location.Uri)!;
        return new SymbolRow(symbol.Name, Container(symbol.ContainerName), NavigationWords.GeneratedPlace(made, string.Create(CultureInfo.InvariantCulture, $"{symbol.Location.Range.Start.Line + 1}")), symbol.Kind, made,
            new TextPosition(symbol.Location.Range.Start.Line, symbol.Location.Range.Start.Character))
        {
            ServerPosition = symbol.Location.Range.Start,
            Generated = symbol.Location.Uri,
        };
    }

    /// <summary>Go to Everything: the solution's symbols and the folder's files in one list ranked as every Go to list ranks
    /// (<see cref="GoToRank"/>); the recent files before anything is typed.</summary>
    private async Task<IReadOnlyList<SymbolRow>> SearchEverything(string query, CancellationToken cancel)
    {
        ProjectSession session = Session;
        string root = session.Index.Root ?? session.Folder ?? string.Empty;
        if (query.Trim().Length == 0)
        {
            return [.. session.Recent.Listed(string.Empty, Editors.ActiveFile?.Path, root).Select(path => FileRow(path))];
        }
        (string named, TextPosition? at) = GoToFilePopup.PlaceIn(query);
        IReadOnlyList<(SymbolRow Row, GoToRank? Rank, GoToPlace Place)> symbols = [];
        try
        {
            symbols = session.CSharp?.Session is { IsLoaded: true } ? await RankedSymbols(named, cancel) : [];
        }
        catch (Lsp.LanguageServerFailed)
        {
            // The files still match without the server.
        }
        IEnumerable<(SymbolRow Row, GoToRank? Rank, GoToPlace Place)> files = session.Index.Ranked(named, 20, HeldBeside(session))
            .Select(found => (FileRow(Path.Combine(root, found.Path), at), (GoToRank?)found.Rank, new GoToPlace(found.Path)));
        List<SymbolRow> rows = [.. GoToRank.Ordered(symbols.Concat(files), found => found.Rank, found => GoToOrigins.KindOf(found.Row.Kind), found => found.Place).Select(found => found.Row)];
        // The recent ones that match and are none of those, as Go to File has them.
        HashSet<string> listed = new(rows.Where(row => row.Kind == SymbolRow.FileKind).Select(row => row.Path), PathNames.Comparer);
        rows.AddRange(session.Recent.Listed(named, Editors.ActiveFile?.Path, root).Where(path => !listed.Contains(path)).Select(path => FileRow(path, at)));
        return rows;

        SymbolRow FileRow(string path, TextPosition? place = null) =>
            SymbolRow.OfFile(path, Words.Verbatim(session.Recent.PlaceOf(path, root)), place ?? new TextPosition(0, 0)) with
            {
                OpensWhole = place is null,
            };
    }

    /// <summary>A symbol's row, at <paramref name="at"/>: where the server put it, as the editor counts its file's lines,
    /// named <paramref name="where"/> (<see cref="FilePlace.Of(string, int, IReadOnlyDictionary{string, string})"/>).</summary>
    private static SymbolRow SymbolRowOf(Lsp.SymbolInformation symbol, string path, Words where, TextPosition at)
    {
        return new SymbolRow(symbol.Name, Container(symbol.ContainerName), where, symbol.Kind, path, at)
        {
            ServerPosition = symbol.Location.Range.Start,
        };
    }

    /// <summary>A server's container ("in Greeter (project Greetings (net10.0))", in the language the server speaks) as a
    /// row names it: the type, or the project, without its framework, for a type.</summary>
    private static string? Container(string? container)
    {
        if (string.IsNullOrEmpty(container))
        {
            return null;
        }
        if ((CSharp.ServerTitles.Holes(container, CSharp.RoslynNames.InProject) ?? CSharp.ServerTitles.Holes(container, CSharp.RoslynNames.InFile))
            ?.GetValueOrDefault(0) is { Length: > 0 } owner)
        {
            return owner.Trim();
        }
        if (CSharp.ServerTitles.Holes(container, CSharp.RoslynNames.Project)?.GetValueOrDefault(0) is { Length: > 0 } project)
        {
            int framework = project.LastIndexOf(" (", StringComparison.Ordinal);
            return (framework > 0 && project.EndsWith(')') ? project[..framework] : project).Trim();
        }
        return container;
    }

    /// <summary>File Structure: the active file's outline (a C# file's types and members, a JSON file's keys), indented,
    /// filtered as typed with the containers of what matches kept.</summary>
    public void ShowFileStructure()
    {
        if (Editors.Active is not { } active || Session.OutlineOf(active) is null)
        {
            parts.Status.Text = (Editors.Active is { } file ? Refusals.NoOutline(file.Name) : Refusals.NoFile);
            return;
        }
        Outline<SymbolRow>? outline = null;
        TextPosition caret = Editors.CodeEditor.CaretPosition;
        SymbolPopup popup = new(NavigationWords.FileStructure(active.Name), NavigationWords.OutlineFilter, async (query, cancel) =>
        {
            // Where the outline comes from now: a server started again while the popup is open has a new document.
            FileOutline source = Session.OutlineOf(active) ?? throw new Lsp.LanguageServerFailed(Refusals.NoOutline(active.Name));
            outline ??= await source.ReadAsync(active.Path, null, cancel);
            IReadOnlyList<SymbolRow> rows = outline.Rows;
            string filter = query.Trim();
            return filter.Length == 0 ? rows : await BackgroundWork.Run(() => FilterOutline(rows, filter), cancel);
        }, initial: _ => outline is { } shown ? Math.Max(0, shown.InnermostAt(caret)) : 0);
        parts.Popups.Show(popup, row =>
        {
            if (row is not null)
            {
                GoTo(row);
            }
        });
    }

    /// <summary>Goes to an outline's row: to its place, and on from there to what the code there names where it leads on (a
    /// scene's connection to its handler).</summary>
    public void GoTo(SymbolRow row)
    {
        NavigateTo(row.Path, row.Position);
        if (row.Leads)
        {
            parts.Declare?.Invoke();
        }
    }

    /// <summary>An outline's rows whose names hold a query or match it by CamelHumps, or whose kind its first word names
    /// (<see cref="SymbolRow.KindNamed"/>: <c>ctor</c>, <c>prop</c>), alone or before a name (<c>prop Na</c>), each with the rows
    /// it is under, as File Structure and the navigation bar's lists narrow as typed.</summary>
    internal static IReadOnlyList<SymbolRow> FilterOutline(IReadOnlyList<SymbolRow> outline, string query)
    {
        if (query.Length == 0)
        {
            return outline;
        }
        int space = query.IndexOf(' ', StringComparison.Ordinal);
        string kind = space < 0 ? query : query[..space];
        string named = space < 0 ? string.Empty : query[(space + 1)..].Trim();
        List<SymbolRow> shown = [];
        List<SymbolRow> path = [];
        // How many of the containers, from the top, are shown already: a match shows all of them.
        int pathShown = 0;
        foreach (SymbolRow row in outline)
        {
            while (path.Count > 0 && path[^1].Depth >= row.Depth)
            {
                path.RemoveAt(path.Count - 1);
            }
            pathShown = Math.Min(pathShown, path.Count);
            bool matches = Names(row, query) || SymbolRow.KindNamed(row.Kind, kind) && (named.Length == 0 || Names(row, named));
            if (matches)
            {
                // The containers of a match stay, so it reads in its place.
                shown.AddRange(path.Skip(pathShown));
                shown.Add(row);
            }
            path.Add(row);
            if (matches)
            {
                pathShown = path.Count;
            }
        }
        return shown;

        static bool Names(SymbolRow row, string typed) => row.Name.Contains(typed, StringComparison.OrdinalIgnoreCase) || FuzzyMatch.Score(typed, row.Name) is not null;
    }

    /// <summary>Go to Line:Column in the file shown.</summary>
    public void ShowGoToLine()
    {
        if (Editors.Active is null)
        {
            return;
        }
        CodeEditor editor = Editors.CodeEditor;
        GoToLinePopup popup = new(editor.CaretPosition, editor.Document.Snapshot.LineCount);
        parts.Popups.Show(popup, position =>
        {
            if (position is { } at)
            {
                editor.JumpTo(at);
            }
        });
    }

    /// <summary>A file's colours over a stretch of it, shifted to the stretch's own offsets, for a place's lines drawn
    /// apart from the file.</summary>
    private sealed class FragmentColours(IHighlighter whole, TextSnapshot text, int start) : IHighlighter
    {
        public event EventHandler? Changed
        {
            add => whole.Changed += value;
            remove => whole.Changed -= value;
        }

        public IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot fragment, int from, int length)
        {
            List<SyntaxSpan> spans = [];
            foreach (SyntaxSpan span in whole.GetSpans(text, start + from, Math.Max(0, Math.Min(length, text.Length - start - from))))
            {
                int spanStart = Math.Max(span.Start - start, 0);
                int spanEnd = Math.Min(span.End - start, fragment.Length);
                if (spanEnd > spanStart)
                {
                    spans.Add(new SyntaxSpan(spanStart, spanEnd - spanStart, span.Kind));
                }
            }
            return spans;
        }
    }
}
