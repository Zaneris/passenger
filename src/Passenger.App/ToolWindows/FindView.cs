using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace Passenger.App.ToolWindows;

/// <summary>One usage as the Find window lists it: where it is (lines and columns from 0), its line's text, what it
/// does there, and the project it is in; or every usage of its line (<see cref="ByLine"/>).</summary>
public sealed record Usage(string Path, int Line, int Column, int Length, string LineText, UsageKind Kind, string Project) : INamesFile
{
    public string? NamedFile => Path;

    private readonly int? declarations;

    /// <summary>Whether it is in generated code: a source generator's, or a file Roslyn takes for one a tool wrote.</summary>
    public bool Generated { get; init; }

    /// <summary>Every stretch of its line a search of text matched, or that a symbol's usages stand at, in the line's order,
    /// each a column and a length, its first the usage's own; null for the usage's own alone.</summary>
    public IReadOnlyList<TextRange>? Places { get; init; }

    /// <summary>The stretches of its line its row marks, each a column and a length: <see cref="Places"/>, else its own.</summary>
    public IReadOnlyList<TextRange> Marked => Places ?? [new TextRange(Column, Length)];

    /// <summary>How many matches or places it stands for: a line's, else one.</summary>
    public int Count => Places?.Count ?? 1;

    /// <summary>How many of its places declare the symbol rather than use it: its own where it is a declaration, else none.</summary>
    public int Declarations
    {
        get => declarations ?? (Kind == UsageKind.Declaration ? 1 : 0);
        init => declarations = value;
    }

    /// <summary>How many usages it stands for, a declaration being none: what every count of a symbol's usages counts.</summary>
    public int Uses => Count - Declarations;

    /// <summary>How many usages some are, as every count of a symbol's says them: those in the person's own code, and those in
    /// generated code apart.</summary>
    public static (int Yours, int Generated) Counted(IReadOnlyList<Usage> usages) =>
        (usages.Where(u => !u.Generated).Sum(u => u.Uses), usages.Where(u => u.Generated).Sum(u => u.Uses));

    /// <summary>A symbol's usages a line at a time, as a search of text lists its matches: a line's in one, its own place its
    /// first in the line's order, every place marked, what it does the first of what they do in the order the Find window
    /// groups them (<see cref="UsageKind"/>'s), its declarations counted apart from its uses.</summary>
    public static List<Usage> ByLine(IEnumerable<Usage> usages)
    {
        List<Usage> lines = [];
        foreach (IGrouping<(string Path, int Line), Usage> line in usages.GroupBy(u => (u.Path, u.Line)))
        {
            Usage[] here = [.. line.DistinctBy(u => (u.Column, u.Length)).OrderBy(u => u.Column)];
            lines.Add(here is [{ } alone] ? alone : here[0] with
            {
                Kind = here.Min(u => u.Kind),
                Places = [.. here.Select(u => new TextRange(u.Column, u.Length))],
                Declarations = here.Count(u => u.Kind == UsageKind.Declaration),
            });
        }
        return lines;
    }
}

/// <summary>The usages of a search the Find window shows alone, where the search has both: those in the person's own
/// code, or those in generated code.</summary>
public enum UsageSide
{
    Yours,
    Generated,
}

/// <summary>A row of the Find window's tree: a kind of usage, a project, a file, or a usage, at its depth. A usage's row
/// follows its file's text while it is open (<see cref="Follow"/>): its place moves with the code around it, and its line
/// number and code are the line's as it reads now. What it says is kept as Words, said in the language in force where it
/// is read.</summary>
public sealed class FindRow(Words said, Words? detail, int depth, Usage? usage, IReadOnlyList<FindRow> children) : Observable, ITreeRow
{
    private bool expanded = true;
    private Words said = said;
    private Words? detail = detail;
    private Usage? usage = usage;

    /// <summary>The usage as its line last read with every place found on it, which a rename of the symbol is read from.</summary>
    private Usage? found = usage;

    /// <summary>What the row says: a group's name, a usage's code.</summary>
    public Words Said
    {
        get => said;
        private set
        {
            if (Set(ref said, value))
            {
                Raise(nameof(Label));
            }
        }
    }

    /// <summary>What the row says in the language in force.</summary>
    public string Label => said.Shown;

    /// <summary>The file a usage is in, or the one whose usages the row holds; null for a group of several.</summary>
    public string? File => usage?.Path ?? (Children is [{ usage: { } first }, ..] ? first.Path : null);

    /// <summary>What it says after: a group's count, a usage's line number.</summary>
    public Words? DetailSaid
    {
        get => detail;
        private set
        {
            if (Set(ref detail, value))
            {
                Raise(nameof(Detail));
            }
        }
    }

    /// <summary>What it says after, in the language in force.</summary>
    public string? Detail => detail?.Shown;

    public int Depth { get; } = depth;

    /// <summary>The usage where it is now, its line's text as it reads now, for a usage's row; null for a group's.</summary>
    public Usage? Usage => usage;

    /// <summary>The usage's place, carried with its file's text while it is open; null for a group's row.</summary>
    internal AnchoredLine? Place { get; } = usage is null ? null : new AnchoredLine(usage.Line, usage.Column);

    public IReadOnlyList<FindRow> Children { get; } = children;

    /// <summary>Reads the usage's place from its anchor and its line from its file's text as it is now, after a change or
    /// as the file is followed, the line's other matches let go of once it reads otherwise; a row shown hears only of what
    /// reads otherwise.</summary>
    internal void Follow(TextSnapshot text)
    {
        if (usage is null || Place is null)
        {
            return;
        }
        bool moved = Place.Follow();
        int line = Math.Min(Place.Line, text.LineCount - 1);
        if (!moved && line == usage.Line && AnchoredLine.Reads(text, line, usage.LineText))
        {
            return;
        }
        string now = text.GetLineText(line);
        bool same = now == usage.LineText;
        usage = usage with { Line = line, Column = Math.Min(Place.Column ?? usage.Column, now.Length), LineText = now, Places = same ? usage.Places : null };
        Said = Words.Verbatim(now.Trim());
        DetailSaid = Words.Verbatim((line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Its symbol was renamed, or that taken back: where its line reads as it was found with each of the symbol's names
    /// there now the one it goes by, the row stands on those again.</summary>
    internal void Named(ListedSymbol of, TextSnapshot text)
    {
        if (usage is null || found is null || usage.Line >= text.LineCount)
        {
            return;
        }
        System.Text.StringBuilder line = new();
        List<TextRange> places = [];
        int from = 0;
        foreach (TextRange place in found.Marked)
        {
            if (place.Start < from || place.End > found.LineText.Length)
            {
                return;
            }
            string was = found.LineText[place.Start..place.End];
            string name = of.Had(was) ? of.Name : was;
            line.Append(found.LineText, from, place.Start - from);
            places.Add(new TextRange(line.Length, name.Length));
            line.Append(name);
            from = place.End;
        }
        line.Append(found.LineText, from, found.LineText.Length - from);
        string now = line.ToString();
        if (now == usage.LineText && usage.Marked.SequenceEqual(places) || text.GetLineText(usage.Line) != now)
        {
            return;
        }
        usage = found = found with
        {
            Path = usage.Path, Line = usage.Line, LineText = now, Column = places[0].Start, Length = places[0].Length, Places = found.Places is null ? null : places,
        };
        Said = Words.Verbatim(now.Trim());
    }

    /// <summary>Its file moved: a usage's row is in the file where it went, and a project's row names its files as they are then.</summary>
    internal void Moved(string from, string to)
    {
        if (usage is not null)
        {
            usage = usage with { Path = PathNames.Moved(usage.Path, from, to) };
        }
        else if (Children is [{ Usage: null }, ..])
        {
            NameFiles();
        }
    }

    /// <summary>Names each file's row under a project's by where its usages are now, apart from another of its name there.</summary>
    private void NameFiles()
    {
        List<(FindRow Row, string Path)> files = [.. Children.SelectMany(c => c.Children is [{ Usage: { } first }, ..] ? new[] { (c, first.Path) } : [])];
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(files.Select(f => f.Path), null);
        foreach ((FindRow row, string path) in files)
        {
            row.Said = Navigation.FilePlace.Name(path, apart);
        }
    }

    public bool Expands => Children.Count > 0;

    public bool IsExpanded
    {
        get => expanded;
        internal set => Set(ref expanded, value);
    }
}

/// <summary>The Find window: a search's usages grouped by what they do (write, read, invocation, import, the declaration
/// last), then project, then file, those in generated code grouped so under a group of their own after them, with the
/// chosen usage's code beside the tree. Each search is a tab to come back to, in the window's header (<see cref="Tabs"/>);
/// where it has usages in generated code, a filter for each side with its count shows one side alone. Enter, F4, a
/// double-click or a usage's menu goes to a usage; Right and Left open and close a group. What a search found in a file
/// open in the editor follows its edits, and the code beside follows its file once typing pauses.</summary>
public sealed class FindView : DockPanel
{
    /// <summary>The most searches kept as tabs; the oldest goes when another comes.</summary>
    private const int TabLimit = 10;

    /// <summary>How long the code beside waits for typing in its file to pause before it shows the file again.</summary>
    private static readonly TimeSpan PreviewPause = TimeSpan.FromMilliseconds(300);

    /// <summary>The group the usages in generated code are under, as its row says it in English.</summary>
    public const string GeneratedGroup = "Generated code";

    private static readonly (UsageKind Kind, Words Name)[] Groups =
    [
        (UsageKind.Write, ToolWindowWords.WriteGroup),
        (UsageKind.Read, ToolWindowWords.ReadGroup),
        (UsageKind.Invocation, ToolWindowWords.InvocationGroup),
        (UsageKind.Import, ToolWindowWords.ImportGroup),
        (UsageKind.Other, ToolWindowWords.UsageGroup),
        (UsageKind.Declaration, ToolWindowWords.DeclarationGroup),
    ];

    private readonly List<Search> searches = [];
    private readonly TreeRows<FindRow> rows = [];
    private readonly ToolTabs.Strip<Search> tabs = new();
    private readonly TreeList list;
    private readonly CodeEditor preview;
    private readonly EmptyState placeholder;

    /// <summary>What the search shown went without, or where it stopped short, above its rows while it did.</summary>
    private readonly TextBlock note;
    private readonly Func<string, string?> textOf;
    private readonly Func<string, CSharpParseOptions> parseOptions;

    /// <summary>The filters for each side, in a bar of their own, shown while the search shown has usages in generated
    /// code.</summary>
    private readonly Border sides;
    private readonly TextBlock yoursCount;
    private readonly TextBlock generatedCount;

    /// <summary>What the list says while the side shown alone has no usages.</summary>
    private readonly EmptyState noneShown;

    private Search? current;
    private UsageSide? alone;

    /// <summary>The open file's text a path has, which its usages follow; null for a file not open.</summary>
    private readonly Func<string, TextDocument?> openText;

    /// <summary>The usages' rows of every search kept, by their file.</summary>
    private readonly Dictionary<string, List<FindRow>> placed = new(PathNames.Comparer);

    /// <summary>The code beside shown again a moment after its file last changed, while the window is shown.</summary>
    private readonly Debounce previewFollows;

    /// <summary>In the visual tree, as a tool window's content is only while it is open in its place or its own window.</summary>
    private bool attached;

    /// <param name="textOf">A file's text as it is now: the open editor's, else the disk's.</param>
    /// <param name="openText">A file's text while it is open in the editor, which the usages in it follow; null for a file
    /// not open.</param>
    /// <param name="parseOptions">What a C# file's preview is parsed with: its project's symbols.</param>
    public FindView(Func<string, string?> textOf, Func<string, TextDocument?> openText, Func<string, CSharpParseOptions> parseOptions)
    {
        this.textOf = textOf;
        this.openText = openText;
        this.parseOptions = parseOptions;
        previewFollows = new Debounce(PreviewPause, () =>
        {
            ShowPreview();
            return Task.CompletedTask;
        });
        YourCode = ToolButtons.Counted(IconKeys.Edit, TokenKeys.Icon, ToolWindowWords.OnlyYourUsages, out yoursCount);
        GeneratedCode = ToolButtons.Counted(IconKeys.Wand, TokenKeys.Icon, ToolWindowWords.OnlyGeneratedUsages, out generatedCount);
        YourCode.Click += (_, _) => Choose(UsageSide.Yours);
        GeneratedCode.Click += (_, _) => Choose(UsageSide.Generated);
        sides = ToolBars.Top(ToolBars.Flow(YourCode, GeneratedCode));
        sides.IsVisible = false;
        tabs.Chosen += (_, search) => ShowSearch(search);
        Children.Add(sides);
        list = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
        };
        ReusedRows.Use(list, Row);
        list.SelectionChanged += (_, _) => ShowPreview();
        TreeKeys.Attach<FindRow>(list, Toggle, row =>
        {
            if (row.Usage is not { } usage)
            {
                return false;
            }
            GoToRequested?.Invoke(this, usage);
            return true;
        }, new ListActs { Files = row => (row as FindRow)?.File, Copied = row => (row as FindRow)?.Usage?.LineText.Trim(), CopyTitle = ToolWindowWords.CopyLine });
        ListMenus.Attach(list, () => Selected is not { Usage: { } chosen } ? [] :
        [
            ListMenus.Source(() => GoToRequested?.Invoke(this, chosen)),
        ]);
        preview = new CodeEditor { FontSize = TypeRamp.Code, IsReadOnly = true, ReadOnlyWhy = Refusals.PreviewReadOnly, ShowErrorStripe = false, LineCommentPrefix = null, Document = new TextDocument() };
        noneShown = new EmptyState(ToolWindowWords.NoUsagesInYourCode) { IsVisible = false };
        PaneSplit body = new(new Panel { Children = { list, noneShown } }, preview, "*,1,*");
        placeholder = new EmptyState(ToolWindowWords.UsagesShownHere);
        placeholder.Offer(AppActions.FindUsages, ActionTitles.FindUsages);
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        note = MutedText.Wrapped(string.Empty);
        note.Margin = new Thickness(Gaps.Normal, Gaps.Tight);
        note.IsVisible = false;
        DockPanel.SetDock(note, Dock.Top);
        DockPanel shown = new() { IsVisible = false, Children = { note, body } };
        Children.Add(new Panel { Children = { shown, placeholder } });
        Body = shown;
    }

    /// <summary>A usage to go to.</summary>
    public event EventHandler<Usage>? GoToRequested;

    /// <summary>An action its empty state's link asks the window for.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>A file opened in the editor: the usages kept in it follow its text from now on, read as it is now.</summary>
    public void Attach(string path, TextDocument text)
    {
        foreach (ListedSymbol of in OfIn(path))
        {
            of.Attach(text);
        }
        if (placed.TryGetValue(path, out List<FindRow>? rows))
        {
            foreach (FindRow row in rows)
            {
                row.Place!.Attach(text);
            }
            Follow(path, text.Snapshot);
        }
    }

    /// <summary>A file closed: its usages stay where they were last read.</summary>
    public void Detach(string path)
    {
        foreach (ListedSymbol of in OfIn(path))
        {
            of.Detach();
        }
        if (placed.TryGetValue(path, out List<FindRow>? rows))
        {
            foreach (FindRow row in rows)
            {
                row.Place!.Detach();
            }
        }
    }

    /// <summary>An open file changed: its usages read their places and lines again, and the code beside, showing it, is
    /// shown again once typing pauses.</summary>
    public void Follow(string path, TextSnapshot text)
    {
        if (placed.TryGetValue(path, out List<FindRow>? rows))
        {
            foreach (FindRow row in rows)
            {
                row.Follow(text);
            }
        }
        // A rename taken back by the file's own undo, which no command tells of.
        if (searches.Any(s => s.Of is { WasRenamed: true } of && PathNames.Same(of.Path, path) && !of.Stands(text)))
        {
            UiThread.Post(() => IdeErrors.Observe(ReadNamesAsync()));
        }
        if (attached && preview.Tag is string previewed && PathNames.Same(previewed, path))
        {
            previewFollows.Restart();
        }
    }

    /// <summary>A file or folder moved: the usages found in it, or in a file it holds, are where it went from now on, their
    /// files' rows named as they are now, and the code beside, showing one, is shown from there.</summary>
    public void Move(string from, string to)
    {
        foreach (string path in placed.Keys.Where(p => PathNames.Within(p, from)).ToList())
        {
            placed.Remove(path, out List<FindRow>? rows);
            string now = PathNames.Moved(path, from, to);
            foreach (FindRow row in rows!)
            {
                row.Moved(from, to);
            }
            if (placed.TryGetValue(now, out List<FindRow>? there))
            {
                there.AddRange(rows);
            }
            else
            {
                placed[now] = rows;
            }
        }
        foreach (Search search in searches)
        {
            search.Of?.Move(from, to);
        }
        foreach (FindRow file in searches.SelectMany(s => Every(s.Roots)).Where(r => r.Usage is null))
        {
            file.Moved(from, to);
        }
        if (attached && preview.Tag is string previewed && PathNames.Within(previewed, from))
        {
            ShowPreview();
        }
    }

    private IEnumerable<ListedSymbol> OfIn(string path) => searches.Select(s => s.Of).OfType<ListedSymbol>().Where(of => PathNames.Same(of.Path, path));

    /// <summary>The symbol the list shown was asked for, or the one its chosen row declares where each does; null for a search of
    /// text's, or with no search shown.</summary>
    public ListedSymbol? Symbol => current?.Of is not { } of ? null
        : current.Declares && Selected?.Usage is { } usage && AssistContext.NameAt(new TextDocument(usage.LineText).Snapshot, usage.Column) is { Length: > 0 } name
            ? new ListedSymbol(name, usage.Path, new TextPosition(usage.Line, usage.Column)) : of;

    /// <summary>A symbol was renamed, its files written: the searches asked for it go by its new name, and their rows stand on
    /// it.</summary>
    public Task RenamedAsync(string old, string now)
    {
        bool any = false;
        foreach (Search search in searches)
        {
            any |= search.Of?.Renamed(old, now) == true;
        }
        return any ? ReadNamesAsync() : Task.CompletedTask;
    }

    /// <summary>Reads what the symbols renamed go by at their places now, after a rename or its undo: their tabs are titled by
    /// it and their rows stand on it, the files not open read off the window's thread.</summary>
    public async Task ReadNamesAsync()
    {
        foreach (Search search in searches.Where(s => s.Of is { WasRenamed: true }).ToList())
        {
            ListedSymbol of = search.Of!;
            FindRow[] listed = [.. Every(search.Roots).Where(r => r.Usage is not null)];
            string[] closed = [.. listed.Select(r => r.Usage!.Path).Append(of.Path).Distinct(PathNames.Comparer).Where(p => openText(p) is null)];
            Dictionary<string, TextSnapshot?> texts = closed.Length == 0 ? [] : await BackgroundWork.Run(() => closed.ToDictionary(p => p, ServerPlaces.Read, PathNames.Comparer));
            if (!searches.Contains(search))
            {
                continue;
            }
            if (Now(of.Path) is { } there && of.Take(there) && of.Titled is { } titled)
            {
                search.Title = titled(of.Name);
                DrawTabs();
            }
            foreach (FindRow row in listed)
            {
                if (Now(row.Usage!.Path) is { } text)
                {
                    row.Named(of, text);
                }
            }

            TextSnapshot? Now(string path) => openText(path)?.Snapshot ?? texts.GetValueOrDefault(path);
        }
        if (attached)
        {
            ShowPreview();
        }
    }

    /// <summary>Shown, or moved to another place: the code beside is its file's as it is now.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        attached = true;
        ShowPreview();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        attached = false;
        previewFollows.Stop();
    }

    /// <summary>A search's usages' rows kept by their file, those of a file open following its text from now on.</summary>
    private void Place(Search search)
    {
        if (search.Of is { } of && openText(of.Path) is { } asked)
        {
            of.Attach(asked);
        }
        foreach (FindRow row in Every(search.Roots).Where(r => r.Place is not null))
        {
            string path = row.Usage!.Path;
            if (!placed.TryGetValue(path, out List<FindRow>? rows))
            {
                placed[path] = rows = [];
            }
            rows.Add(row);
            if (openText(path) is { } text)
            {
                row.Place!.Attach(text);
                row.Follow(text.Snapshot);
            }
        }
    }

    /// <summary>A search's usages let go of as it goes, each file's taken out of its list at once.</summary>
    private void Unplace(Search search)
    {
        search.Of?.Detach();
        HashSet<FindRow> going = [];
        foreach (FindRow row in Every(search.Roots).Where(r => r.Place is not null))
        {
            row.Place!.Detach();
            going.Add(row);
        }
        foreach ((string path, List<FindRow> rows) in placed.ToList())
        {
            if (rows.RemoveAll(going.Contains) > 0 && rows.Count == 0)
            {
                placed.Remove(path);
            }
        }
    }

    private static IEnumerable<FindRow> Every(IEnumerable<FindRow> level) => level.SelectMany(row => Every(row.Children).Prepend(row));

    /// <summary>A side was chosen to show alone, or both again, by its filter (<see cref="Alone"/>).</summary>
    public event EventHandler? AloneChanged;

    /// <summary>The searches' tabs, for the window's header, where they give way as every header's tabs do.</summary>
    public Control Tabs => tabs;

    /// <summary>The filter showing only the usages in the person's own code, with how many the search has.</summary>
    public ToggleButton YourCode { get; }

    /// <summary>The filter showing only the usages in generated code, with how many the search has.</summary>
    public ToggleButton GeneratedCode { get; }

    /// <summary>The side shown alone in a search that has both, null for both; the rows follow at once.</summary>
    public UsageSide? Alone
    {
        get => alone;
        set
        {
            if (alone != value)
            {
                alone = value;
                Filter();
            }
        }
    }

    /// <summary>The visible rows of the search shown.</summary>
    public IReadOnlyList<FindRow> Rows => rows;

    /// <summary>The searches kept, by their tabs' titles in English, the latest last.</summary>
    public IReadOnlyList<string> Searches => [.. searches.Select(s => s.Title.English)];

    /// <summary>The search shown, by its title in English.</summary>
    public string? Shown => current?.Title.English;

    /// <summary>The usages or matches of the search shown, the side shown alone where one is, in the order its rows list
    /// them: Vim mode's quickfix list.</summary>
    public IReadOnlyList<Usage> Places => current is not { } search ? []
        : [.. (alone switch { UsageSide.Yours => search.Yours, UsageSide.Generated => search.Generated is { } made ? [made] : [], _ => search.Roots })
            .SelectMany(Leaves)];

    private static IEnumerable<Usage> Leaves(FindRow row) => row.Usage is { } usage ? [usage] : row.Children.SelectMany(Leaves);

    /// <summary>Next or Previous Occurrence: the usage after the row chosen (before it, going back) in the order the rows
    /// list them, wrapping, the first (the last) where none is chosen; its groups opened and its row chosen. With which of
    /// how many it is; null where the search shown lists none.</summary>
    public (Usage Usage, int Number, int Count)? Step(bool forward)
    {
        List<(FindRow Row, FindRow[] Above)> order = [];
        foreach (FindRow root in current is { } search ? ShownGroups(search) : [])
        {
            Walk(root, [], order);
        }
        List<FindRow> usages = [.. order.Where(o => o.Row.Usage is not null).Select(o => o.Row)];
        int from = Selected is { } chosen ? order.FindIndex(o => o.Row == chosen) : -1;
        for (int step = 1; step <= order.Count && usages.Count > 0; step++)
        {
            int at = from < 0 ? (forward ? step - 1 : order.Count - step) : (((from + (forward ? step : -step)) % order.Count) + order.Count) % order.Count;
            if (order[at] is { Row.Usage: { } usage } found)
            {
                foreach (FindRow group in found.Above)
                {
                    Expand(group);
                }
                list.SelectedItem = found.Row;
                return (usage, usages.IndexOf(found.Row) + 1, usages.Count);
            }
        }
        return null;

        static void Walk(FindRow row, FindRow[] above, List<(FindRow, FindRow[])> order)
        {
            order.Add((row, above));
            foreach (FindRow child in row.Children)
            {
                Walk(child, [.. above, row], order);
            }
        }
    }

    /// <summary>What the search shown went without, or where a search of text stopped short, as it says above its rows;
    /// null when it did neither.</summary>
    public Words? Without => current?.Without;

    /// <summary>The code beside the tree: the chosen usage's file, scrolled to it.</summary>
    public CodeEditor Preview => preview;

    public FindRow? Selected
    {
        get => list.SelectedItem as FindRow;
        set => list.SelectedItem = value;
    }

    private DockPanel Body { get; }

    /// <summary>Gives the tree the keys, as a click on a row does: the chosen row's, the first chosen where none is.</summary>
    public void FocusRows() => ListKeys.Hold(list, chooseFirst: true);

    /// <summary>A new search's usages in a tab of their own, its groups open but several declarations, and the first usage chosen, with what the
    /// search went without above them (<paramref name="without"/>), when it went without anything. Those in generated
    /// code are grouped alike under <see cref="GeneratedGroup"/>, after the rest.</summary>
    /// <param name="of">The symbol they were asked for, where one was (<see cref="Symbol"/>).</param>
    /// <param name="declares">Whether each declares a symbol of its own.</param>
    public void Show(Words title, IReadOnlyList<Usage> usages, Words? without = null, ListedSymbol? of = null, bool declares = false)
    {
        List<Usage> yours = [.. usages.Where(u => !u.Generated)];
        List<Usage> generated = [.. usages.Where(u => u.Generated)];
        FindRow? made = generated.Count == 0 ? null : new FindRow(ToolWindowWords.GeneratedCodeGroup, Counted(generated), 0, null, Kinds(generated, 1));
        Keep(new Search(title, Kinds(yours, 0), yours.Sum(u => u.Uses), made, generated.Sum(u => u.Uses), without) { Of = of, Declares = declares });
    }

    /// <summary>What a group of a symbol's usages counts: its uses, else, holding only declarations, those.</summary>
    private static Words Counted(IReadOnlyCollection<Usage> group) => group.Sum(u => u.Uses) is int uses && (uses > 0 || group.Count == 0)
        ? ToolWindowWords.UsagesCounted(uses)
        : ToolWindowWords.DeclarationsCounted(group.Sum(u => u.Declarations));

    /// <summary>A text search's lines with matches in a tab of their own, a row a line with each match on it
    /// (<see cref="Usage.Places"/>), grouped by project, then file, the first chosen; each group counts its matches, with a
    /// "+" where it holds a file listed only in part (<paramref name="inPart"/>), and what the search said of where it
    /// stopped short (<paramref name="stopped"/>) stands above them.</summary>
    public void ShowMatches(Words title, IReadOnlyList<Usage> lines, Words? stopped = null, IReadOnlyCollection<string>? inPart = null) =>
        Keep(new Search(title, Projects(lines, 0, group =>
        {
            int count = group.Sum(u => u.Count);
            return group.Any(u => inPart?.Contains(u.Path, PathNames.Comparer) == true) ? Navigation.NavigationWords.MostMatches(count) : ToolWindowWords.MatchesCounted(count);
        }), lines.Sum(u => u.Count), null, 0, stopped));

    /// <summary>A new search in a tab of its own, shown, its usages following their open files; the oldest goes past the
    /// limit.</summary>
    private void Keep(Search search)
    {
        searches.Add(search);
        Place(search);
        if (searches.Count > TabLimit)
        {
            Unplace(searches[0]);
            searches.RemoveAt(0);
        }
        ShowSearch(search);
    }

    /// <summary>Usages grouped by what they do, then project, then file, the groups of what they do at a depth; several
    /// declarations after what uses them stand closed.</summary>
    private static List<FindRow> Kinds(IReadOnlyList<Usage> usages, int depth)
    {
        List<FindRow> roots = [];
        foreach ((UsageKind kind, Words name) in Groups)
        {
            List<Usage> ofKind = [.. usages.Where(u => u.Kind == kind)];
            if (ofKind.Count == 0)
            {
                continue;
            }
            roots.Add(new FindRow(name, Counted(ofKind), depth, null, Projects(ofKind, depth + 1, Counted)) { IsExpanded = kind != UsageKind.Declaration || ofKind.Count == 1 || roots.Count == 0 });
        }
        return roots;
    }

    /// <summary>Usages or lines of matches grouped by project, then file, at a depth, each group counted as
    /// <paramref name="counted"/> says of its rows.</summary>
    private static List<FindRow> Projects(IReadOnlyList<Usage> usages, int depth, Func<IReadOnlyCollection<Usage>, Words> counted) =>
        [.. usages.GroupBy(u => u.Project).OrderBy(g => g.Key, StringComparer.Ordinal).Select(project =>
            new FindRow(ProjectSession.ProjectGroup(project.Key), counted([.. project]), depth, null, [.. Files(project).Select(file =>
                new FindRow(file.Name, counted([.. file.Usages]), depth + 1, null, [.. file.Usages.OrderBy(u => u.Line).ThenBy(u => u.Column).Select(u =>
                    new FindRow(Words.Verbatim(u.LineText.Trim()), Words.Verbatim((u.Line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)), depth + 2, u, []))]))]))];

    /// <summary>A project's usages by file, each named apart from another of its name there.</summary>
    private static IEnumerable<(Words Name, IGrouping<string, Usage> Usages)> Files(IEnumerable<Usage> usages)
    {
        List<IGrouping<string, Usage>> files = [.. usages.GroupBy(u => u.Path).OrderBy(g => g.Key, StringComparer.Ordinal)];
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(files.Select(f => f.Key), null);
        return files.Select(f => (Navigation.FilePlace.Name(f.Key, apart), f));
    }

    /// <summary>Shows a kept search again, as a click on its tab does, by its title in English.</summary>
    public void ShowSearch(string title)
    {
        if (searches.FirstOrDefault(s => s.Title.English == title) is { } search)
        {
            ShowSearch(search);
        }
    }

    public void Expand(FindRow row)
    {
        if (row.IsExpanded || !row.Expands || !rows.Contains(row))
        {
            return;
        }
        row.IsExpanded = true;
        rows.Open(row, TreeRows<FindRow>.Shown(row.Children, r => r.Children));
        Choose(row);
    }

    public void Collapse(FindRow row)
    {
        if (!row.IsExpanded || !rows.Contains(row))
        {
            return;
        }
        row.IsExpanded = false;
        rows.Close(row);
        Choose(row);
    }

    /// <summary>Opens every group of the search shown, the chosen row kept chosen.</summary>
    public void ExpandAll() => ShowAll(expanded: true);

    /// <summary>Closes every group of the search shown down to those at the top, the first chosen where the chosen row
    /// is under one.</summary>
    public void CollapseAll() => ShowAll(expanded: false);

    private void ShowAll(bool expanded)
    {
        if (current is null)
        {
            return;
        }
        FindRow? chosen = Selected;
        foreach (FindRow row in Every(current.Roots))
        {
            row.IsExpanded = expanded && row.Expands;
        }
        rows.Show([.. TreeRows<FindRow>.Shown(ShownGroups(current), r => r.Children)]);
        list.SelectedItem = chosen is not null && rows.Contains(chosen) ? chosen : rows.FirstOrDefault();
    }

    /// <summary>Opens a group, or closes it, as a click on its chevron does.</summary>
    public void Toggle(FindRow row)
    {
        if (row.IsExpanded)
        {
            Collapse(row);
        }
        else
        {
            Expand(row);
        }
    }

    private void ShowSearch(Search search)
    {
        current = search;
        rows.Show([.. TreeRows<FindRow>.Shown(ShownGroups(search), r => r.Children)]);
        ShownWords.Set(note, TextBlock.TextProperty, search.Without);
        note.IsVisible = search.Without is not null;
        Body.IsVisible = true;
        placeholder.IsVisible = false;
        DrawTabs();
        DrawSides();
        list.SelectedItem = rows.FirstOrDefault(r => r.Usage is not null);
    }

    /// <summary>The groups of a search the rows show: both sides, else the side shown alone where it has both.</summary>
    private IReadOnlyList<FindRow> ShownGroups(Search search) => search.Generated is not { } made ? search.Yours
        : alone == UsageSide.Yours ? search.Yours
        : alone == UsageSide.Generated ? [made]
        : [.. search.Yours, made];

    /// <summary>A side's filter clicked: that side alone, or both again where it was alone already.</summary>
    private void Choose(UsageSide side)
    {
        Alone = alone == side ? null : side;
        AloneChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The rows of the side or sides shown now, the chosen row kept where it still shows, else the first usage.</summary>
    private void Filter()
    {
        if (current is null)
        {
            return;
        }
        FindRow? chosen = Selected;
        rows.Show([.. TreeRows<FindRow>.Shown(ShownGroups(current), r => r.Children)]);
        list.SelectedItem = chosen is not null && rows.Contains(chosen) ? chosen : rows.FirstOrDefault(r => r.Usage is not null) ?? rows.FirstOrDefault();
        DrawSides();
    }

    /// <summary>The filters with each side's count, pressed for the side shown alone, while the search shown has both.</summary>
    private void DrawSides()
    {
        sides.IsVisible = current?.Generated is not null;
        ShownWords.SetText(yoursCount, Numbers.Words(current?.YoursCount ?? 0));
        ShownWords.SetText(generatedCount, Numbers.Words(current?.GeneratedCount ?? 0));
        YourCode.IsChecked = sides.IsVisible && alone == UsageSide.Yours;
        GeneratedCode.IsChecked = sides.IsVisible && alone == UsageSide.Generated;
        noneShown.IsVisible = rows.Count == 0 && current is { Generated: not null } && alone == UsageSide.Yours;
    }

    private void DrawTabs()
    {
        tabs.Clear();
        foreach (Search search in searches)
        {
            tabs.Add(search, search.Title, () => Close(search));
        }
        if (current is not null)
        {
            tabs.Choice = current;
        }
    }

    private void Close(Search search)
    {
        int at = searches.IndexOf(search);
        searches.Remove(search);
        Unplace(search);
        if (search != current)
        {
            DrawTabs();
            return;
        }
        if (searches.Count > 0)
        {
            ShowSearch(searches[Math.Min(at, searches.Count - 1)]);
            return;
        }
        ShowNone();
    }

    /// <summary>Lets go of every search kept, and of the file shown beside: the folder they were made in is left.</summary>
    public void LetGo()
    {
        foreach (Search search in searches)
        {
            Unplace(search);
        }
        searches.Clear();
        ShowNone();
        previewFollows.Stop();
        (preview.Highlighter as IDisposable)?.Dispose();
        preview.Highlighter = null;
        preview.Document = new TextDocument();
        preview.Tag = null;
    }

    /// <summary>The empty window's words, no search kept.</summary>
    private void ShowNone()
    {
        current = null;
        rows.Clear();
        DrawSides();
        tabs.Clear();
        Body.IsVisible = false;
        placeholder.IsVisible = true;
    }

    private void ShowPreview()
    {
        if (Selected?.Usage is not { } usage || textOf(usage.Path) is not { } text)
        {
            return;
        }
        if (preview.Tag as string != usage.Path || preview.Document.Snapshot.ToString() != text)
        {
            TextDocument document = new(text);
            preview.Document = document;
            (preview.Highlighter as IDisposable)?.Dispose();
            preview.SetGuideSource(Languages.Language.ForPath(usage.Path).Blocks, null);
            preview.Highlighter = Languages.Highlighters.For(Languages.Language.ForPath(usage.Path), document, parseOptions(usage.Path));
            preview.Tag = usage.Path;
        }
        // Every place its row marks, each held to the text and to its line.
        TextSnapshot snapshot = preview.Document.Snapshot;
        int line = Math.Min(usage.Line, snapshot.LineCount - 1);
        int lineStart = snapshot.GetLineStart(line);
        int width = snapshot.GetLine(line).Length;
        preview.SetHighlights([.. usage.Marked.Select(m => new TextRange(lineStart + Math.Min(m.Start, width), Math.Clamp(m.Length, 0, Math.Max(0, width - m.Start))))], 0);
        int column = Math.Min(usage.Column, width);
        preview.GoTo(new TextRange(lineStart + column, Math.Clamp(usage.Length, 0, width - column)));
    }

    /// <summary>A group opened or closed is the one chosen.</summary>
    private void Choose(FindRow row) => list.SelectedItem = row;

    /// <summary>A row for whichever group or usage the list hands its container: a group's chevron, a file's icon, its
    /// name and count; a usage's line number and its code around it, the usage bold (<see cref="MarkedCode"/>). Narrowed,
    /// the name or code ends in an ellipsis, a name's whole words in its tip, the line number and count kept whole.</summary>
    private Control Row()
    {
        TextBlock number = new TextBlock { Classes = { StyleClasses.Code }, MinWidth = 36, VerticalAlignment = VerticalAlignment.Center };
        number.Classes.Add(StyleClasses.Muted);
        RowExpander chevron = RowExpander.Of<FindRow>(Toggle);
        RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0) };
        TextBlock label = new() { VerticalAlignment = VerticalAlignment.Center };
        // A usage is heard by its line, after its number.
        MarkedCode code = new();
        ReusedRows.Names(code.Words);
        TextBlock count = new() { Classes = { StyleClasses.Caption }, Margin = new Thickness(Gaps.Wide, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        count.Classes.Add(StyleClasses.Muted);
        ShrinkingRow.SetKeepsWidth(number, true);
        ShrinkingRow.SetKeepsWidth(count, true);
        ShrinkingRow panel = new() { Height = ListRow.Height, Children = { number, chevron, icon, label, code.Words, count } };
        return panel.Showing<FindRow>(row =>
        {
            panel.Margin = ListRow.Indent(row.Depth);
            bool usage = row.Usage is not null;
            number.IsVisible = usage;
            ShownWords.Set(number, TextBlock.TextProperty, usage ? row.DetailSaid : null);
            chevron.IsVisible = !usage;
            chevron.IsOpen = row.IsExpanded;
            FindRow? file = !usage && row.Children.FirstOrDefault()?.Usage is not null ? row.Children[0] : null;
            icon.IsVisible = file is not null;
            icon.DataKey = file is { Usage: { } first } ? Explorer.FileIcons.FileKey(first.Path) : null;
            icon.ForegroundKey = file is { Usage: { } at } ? Explorer.FileIcons.FileBrushKey(at.Path) : null;
            label.IsVisible = !usage;
            ShownWords.Set(label, TextBlock.TextProperty, usage ? null : row.Said);
            label.Classes.Set(StyleClasses.Strong, row.Depth == 0);
            code.Words.IsVisible = usage;
            if (row.Usage is { } shown)
            {
                code.Show(shown.LineText, shown.Marked);
            }
            count.IsVisible = !usage;
            ShownWords.Set(count, TextBlock.TextProperty, usage ? null : row.DetailSaid);
        });
    }

    /// <summary>A search: its usages in the person's own code grouped, and those in generated code under one group of their
    /// own where it has any, with how many each side has.</summary>
    private sealed record Search(Words Title, IReadOnlyList<FindRow> Yours, int YoursCount, FindRow? Generated, int GeneratedCount, Words? Without)
    {
        public Words Title { get; set; } = Title;

        /// <summary>The symbol it was asked for; null for a search of text.</summary>
        public ListedSymbol? Of { get; init; }

        /// <summary>Whether each of its rows declares a symbol of its own.</summary>
        public bool Declares { get; init; }

        /// <summary>Every group at the top, whether shown or not.</summary>
        public IReadOnlyList<FindRow> Roots => Generated is { } made ? [.. Yours, made] : Yours;
    }
}
