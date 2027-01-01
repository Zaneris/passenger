using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.Navigation;

/// <summary>A place a symbol popup offers: a type, a member, a file. <see cref="Depth"/> indents it under its
/// container (File Structure's members under their type); its detail (": int", a scene's part) said in each reader's
/// language.</summary>
public sealed record SymbolRow(string Name, Words? Detail, Words? Where, SymbolKind Kind, string Path, TextPosition Position, int Depth = 0, int? EndLine = null) : INamesFile
{
    /// <summary>The file of a file's row (Recent Files', Go to Everything's); a symbol's names none.</summary>
    public string? NamedFile => Kind == FileKind && Generated is null && Path.Length > 0 ? Path : null;

    /// <summary>Whether a line (from zero) is inside the declaration: the caret's member is chosen when File
    /// Structure opens.</summary>
    public bool Spans(int line) => Position.Line <= line && line <= (EndLine ?? Position.Line);

    /// <summary>Where the language server put it, in its lines, read again in its file as it is gone to, which may have
    /// changed since the row's <see cref="Position"/> was read from it.</summary>
    public Passenger.Lsp.LspPosition? ServerPosition { get; init; }

    /// <summary>The server's URI of the source generator's document it is declared in, whose place is read as it is gone to;
    /// null for one in a file of the folder's.</summary>
    public string? Generated { get; init; }

    /// <summary>Whether going to it goes on from its place to what the code there names, as Go to Declaration does: a Godot
    /// scene's connection to its handler.</summary>
    public bool Leads { get; init; }

    /// <summary>Whether going to it opens its file whole, as Go to File opens a file named without a line: Go to
    /// Everything's files.</summary>
    public bool OpensWhole { get; init; }

    /// <summary>The line of a file a text search matched, its matches on it, which going to it selects the first of:
    /// Search Everywhere's Text group (<see cref="TextKind"/>).</summary>
    public Workspace.SearchLine? Matched { get; init; }

    /// <summary>A file's row, by its name and the folder it is in; a migration's by the migration's name and when it was made.</summary>
    public static SymbolRow OfFile(string path, Words? folder, TextPosition at) => Migrations.MigrationFile.Of(path) is { } migration
        ? new SymbolRow(migration.Name, migration.When, folder, FileKind, path, at) : new SymbolRow(System.IO.Path.GetFileName(path), null, folder, FileKind, path, at);

    /// <summary>A file, not a symbol: shown with its file icon (Go to Everything's files, a scene's script).</summary>
    public const SymbolKind FileKind = default;

    /// <summary>A node of a Godot scene: a kind of Passenger's own, past the protocol's, so no server's symbol is taken for one.</summary>
    public const SymbolKind NodeKind = (SymbolKind)101;

    /// <summary>A heading of a Markdown file, a kind of Passenger's own as <see cref="NodeKind"/> is: a JSON or YAML string's
    /// key is the protocol's String.</summary>
    public const SymbolKind HeadingKind = (SymbolKind)102;

    /// <summary>A component of a Windows Forms form's design, a kind of Passenger's own as <see cref="NodeKind"/> is.</summary>
    public const SymbolKind ComponentKind = (SymbolKind)103;

    /// <summary>An object element of a XAML file, a kind of Passenger's own as <see cref="NodeKind"/> is.</summary>
    public const SymbolKind ElementKind = (SymbolKind)104;

    /// <summary>A statement of C# around a Razor file's markup (<c>if (…)</c>, <c>foreach (…)</c>), and a directive that says what
    /// the file is (<c>@page</c>), kinds of Passenger's own as <see cref="NodeKind"/> is.</summary>
    public const SymbolKind StatementKind = (SymbolKind)108;
    public const SymbolKind DirectiveKind = (SymbolKind)109;

    /// <summary>A line of text a search matched (<see cref="Matched"/>), a kind of Passenger's own as <see cref="NodeKind"/> is.</summary>
    public const SymbolKind TextKind = (SymbolKind)105;

    /// <summary>The heading over a group of rows, never chosen: its words its <see cref="Detail"/>, what it counts its
    /// <see cref="Where"/>.</summary>
    public const SymbolKind GroupKind = (SymbolKind)106;

    /// <summary>The row carrying a query on to Find in Files: its words its <see cref="Detail"/>, its keys its <see cref="Where"/>.</summary>
    public const SymbolKind FindAllKind = (SymbolKind)107;

    /// <summary>A kind in words: its name first, as a screen reader says it after a row's name, then the shorter words a
    /// person types for it in an outline's search (<c>ctor</c>, <c>prop</c>), Passenger's own kinds by what they are.</summary>
    public static IReadOnlyList<string> KindWords(SymbolKind kind) => kind switch
    {
        FileKind => ["file"],
        NodeKind => ["node"],
        HeadingKind => ["heading"],
        ComponentKind => ["component"],
        ElementKind => ["element"],
        StatementKind => ["statement"],
        DirectiveKind => ["directive"],
        SymbolKind.Constructor => ["constructor", "ctor"],
        SymbolKind.Property => ["property", "prop"],
        SymbolKind.Constant => ["constant", "const"],
        SymbolKind.Function => ["function", "func"],
        SymbolKind.Variable => ["variable", "var"],
        SymbolKind.TypeParameter => ["type parameter", "typeparam"],
        _ => [SymbolKinds.Name(kind)],
    };

    /// <summary>Whether a word typed names a kind: one of its words (<see cref="KindWords"/>) whole, or the start of one
    /// three letters on (<c>meth</c>).</summary>
    public static bool KindNamed(SymbolKind kind, string word) =>
        KindWords(kind).Any(w => w.Equals(word, StringComparison.OrdinalIgnoreCase) || word.Length >= 3 && w.StartsWith(word, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A query over symbols, answered as it is typed (a moment after the last key, the previous answer given
/// up): Go to Symbol, Go to Everything, File Structure and Recent Files, whose switch (Show edited only) asks again as it
/// turns. Up and Down move, Enter goes, Escape leaves. A search the language server cannot answer fails with a
/// <see cref="LanguageServerFailed"/>, whose message the popup shows. Search Everywhere's text matched joins its rows as
/// it lands, under its heading (<see cref="TextGroup"/>), the keymap's Find in Files keys carrying the query on there.</summary>
public sealed class SymbolPopup : SearchPopup<SymbolRow>
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(120);

    private readonly Func<string, CancellationToken, Task<IReadOnlyList<SymbolRow>>> search;
    private readonly Debounce typing;
    private readonly Func<Words>? nothingYet;
    private readonly TextGroup? text;
    private readonly Func<Words?>? without;
    private CancellationTokenSource? asking;

    /// <summary>The query the search's rows answer, and the rows, which the text matched joins once it answers the same.</summary>
    private (string For, IReadOnlyList<SymbolRow> Rows)? searched;

    /// <param name="initial">Which of the first rows to choose before anything is typed (the caret's member), given here so
    /// a search that answers at once chooses it too.</param>
    /// <param name="nothingYet">What it says with nothing typed and nothing to list (Recent Files with no other file), else Nothing matches.</param>
    /// <param name="without">What the rows of a query go without, said under them; null for nothing.</param>
    /// <param name="text">The folder's text searched for the query too, its lines after the rows (Search Everywhere's).</param>
    public SymbolPopup(Words title, Words placeholder, Func<string, CancellationToken, Task<IReadOnlyList<SymbolRow>>> search, string? initialQuery = null,
        (Words Label, bool Checked)? option = null, Func<IReadOnlyList<SymbolRow>, int>? initial = null, double width = PopupFrame.Wide, Func<Words>? nothingYet = null,
        TextGroup? text = null, Func<Words?>? without = null)
        : base(title, placeholder, width, initialQuery, option)
    {
        this.search = search;
        this.nothingYet = nothingYet;
        this.text = text;
        this.without = without;
        Initial = initial;
        typing = new Debounce(Pause, Refresh);
        if (text is not null)
        {
            text.Landed += (_, _) => Join();
            text.Follow(() => Query);
        }
        IdeErrors.Observe(Refresh());
    }

    /// <summary>The popup's switch turned, before it asks again; its search reads what it is now.</summary>
    public event EventHandler<bool>? OptionChanged;

    /// <summary>The answer to the query as it now is is in.</summary>
    public bool IsSettled { get; private set; }

    /// <summary>Which of the first rows to choose (the caret's member), before anything is typed.</summary>
    public Func<IReadOnlyList<SymbolRow>, int>? Initial { get; }

    protected override void QueryChanged()
    {
        typing.Restart();
        text?.Retyped();
    }

    /// <summary>The query without the line after a file's name ("Foo.cs:20").</summary>
    protected override string Named => GoToFilePopup.PlaceIn(Query).Name;

    protected override bool IsHeading(SymbolRow row) => row.Kind == SymbolRow.GroupKind;

    /// <summary>The keymap's Find in Files keys, which carry the query on there while the popup searches the text too.</summary>
    protected override bool OwnsKey(KeyEventArgs e) => text is not null && AppActions.Presses(AppActions.FindInFiles, e);

    protected override bool TakesKey(KeyEventArgs e)
    {
        if (!OwnsKey(e))
        {
            return false;
        }
        Answer(text!.OnToFindInFiles);
        return true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        text?.Stop();
    }

    protected override void OptionTurned()
    {
        OptionChanged?.Invoke(this, IsOptionChecked);
        IdeErrors.Observe(Refresh());
    }

    protected override Control Row() => text is null ? ReusedRow() : GroupedRow(text.Ligatures);

    /// <summary>What it searches has more in it now (the folder's files listed): asks again, the row chosen staying chosen.</summary>
    public async Task AgainAsync()
    {
        SymbolRow? chosen = Selected;
        await Refresh();
        if (chosen is not null && IsSettled && Rows.Contains(chosen))
        {
            Selected = chosen;
        }
    }

    private async Task Refresh()
    {
        asking?.Cancel();
        CancellationTokenSource mine = asking = new CancellationTokenSource();
        IsSettled = false;
        BackgroundWork.Begin();
        try
        {
            IReadOnlyList<SymbolRow> found = await search(Query, mine.Token);
            if (mine.IsCancellationRequested)
            {
                return;
            }
            searched = (Query, found);
            Show(Joined(found), Nothing, Initial is { } initial && Query.Length == 0 ? initial(found) : 0);
            NoteUnder(Query.Trim().Length == 0 ? null : without?.Invoke());
            IsSettled = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (LanguageServerFailed failed)
        {
            Say(failed.Said);
            NoteUnder(null);
            IsSettled = true;
        }
        finally
        {
            BackgroundWork.End();
        }
    }

    /// <summary>What it says where nothing is listed.</summary>
    private Words Nothing => Query.Trim().Length == 0 && nothingYet is { } yet ? yet() : SharedWords.NothingMatches;

    /// <summary>The search's rows, and after them the text matched for the same query.</summary>
    private IReadOnlyList<SymbolRow> Joined(IReadOnlyList<SymbolRow> found) =>
        text?.Found is { } matched && matched.For == Query.Trim() && matched.Rows.Count > 0 ? [.. found, .. matched.Rows] : found;

    /// <summary>The text matched joins the rows listed for the query it answers, the row chosen staying chosen; until the
    /// search's rows for it are in, they take it in as they land.</summary>
    private void Join()
    {
        if (searched is not { } shown || shown.For != Query)
        {
            return;
        }
        int chosen = 0;
        for (int i = 0; Selected is { } row && i < Rows.Count; i++)
        {
            chosen = ReferenceEquals(Rows[i], row) ? i : chosen;
        }
        Show(Joined(shown.Rows), Nothing, chosen);
    }

    /// <summary>A row of a list that holds the text matched too: a symbol's or a file's as every symbol list draws it, a line
    /// matched (its file's icon, its code with each match bold, where it is: <see cref="MarkedCode"/>, <see cref="FilePlace"/>),
    /// the group's heading with what it found at its end, or the row on to Find in Files with its keys.</summary>
    private static Control GroupedRow(bool ligatures)
    {
        (ShrinkingRow symbol, Action<SymbolRow> showSymbol) = Made();
        RowIcon icon = new() { Margin = SymbolBadge.AsWide, VerticalAlignment = VerticalAlignment.Center };
        MarkedCode code = new(ligatures);
        // Where the line is stays whole, its code giving way.
        TextBlock place = ListRow.DetailText();
        ShrinkingRow.SetKeepsWidth(place, true);
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { icon, code.Words, place } };
        TextBlock heading = ListRow.Heading();
        // The popup's rows start at its list's edge, and the heading with them.
        heading.Margin = new Thickness(0, heading.Margin.Top, 0, heading.Margin.Bottom);
        TextBlock found = ListRow.DetailText();
        found.Margin = new Thickness(found.Margin.Left, heading.Margin.Top, found.Margin.Right, heading.Margin.Bottom);
        ShrinkingRow headed = new() { Children = { heading, found } };
        RowIcon onward = new() { Margin = SymbolBadge.AsWide, VerticalAlignment = VerticalAlignment.Center, DataKey = IconKeys.Search };
        TextBlock all = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        // Its keys stay whole, a shortcut cut short naming none.
        TextBlock keys = ListRow.DetailText();
        ShrinkingRow.SetKeepsWidth(keys, true);
        ShrinkingRow more = new() { Height = ListRow.Height, Children = { onward, all, keys } };
        Panel row = new() { Children = { symbol, line, headed, more } };
        return row.Showing<SymbolRow>(shown =>
        {
            symbol.IsVisible = shown.Kind is not (SymbolRow.TextKind or SymbolRow.GroupKind or SymbolRow.FindAllKind);
            line.IsVisible = shown.Kind == SymbolRow.TextKind;
            headed.IsVisible = shown.Kind == SymbolRow.GroupKind;
            more.IsVisible = shown.Kind == SymbolRow.FindAllKind;
            switch (shown)
            {
                case { Kind: SymbolRow.TextKind, Matched: { } matched }:
                    icon.DataKey = Explorer.FileIcons.FileKey(shown.Path);
                    icon.ForegroundKey = Explorer.FileIcons.FileBrushKey(shown.Path);
                    code.Show(matched.LineText, matched.Places);
                    ShownWords.Set(place, TextBlock.TextProperty, shown.Where);
                    ShownWords.Set(line, ToolTip.TipProperty, Words.Verbatim(shown.Path));
                    break;
                case { Kind: SymbolRow.GroupKind }:
                    ShownWords.Set(heading, TextBlock.TextProperty, shown.Detail);
                    ShownWords.Set(found, TextBlock.TextProperty, shown.Where);
                    break;
                case { Kind: SymbolRow.FindAllKind }:
                    ShownWords.Set(all, TextBlock.TextProperty, shown.Detail);
                    ShownWords.Set(keys, TextBlock.TextProperty, shown.Where);
                    break;
                default:
                    showSymbol(shown);
                    break;
            }
        });
    }

    /// <summary>A symbol's row as every symbol list draws it, made once for a list's container and showing each symbol it
    /// is handed: its badge (a file's icon for a file), its name and type, where it is.</summary>
    public static Control ReusedRow()
    {
        (ShrinkingRow row, Action<SymbolRow> show) = Made();
        return row.Showing(show);
    }

    /// <summary>A symbol's row (<see cref="ReusedRow"/>) and how it shows a symbol it is handed.</summary>
    private static (ShrinkingRow Row, Action<SymbolRow> Show) Made()
    {
        RowIcon icon = new() { Margin = SymbolBadge.AsWide, VerticalAlignment = VerticalAlignment.Center };
        SymbolBadge badge = SymbolBadge.Of();
        TextBlock where = ListRow.DetailText(path: true);
        FoundName name = new() { [DockPanel.DockProperty] = Dock.Left };
        // A member's type follows its name close, as "Sum(int): decimal"; a container stands apart.
        TextBlock detail = new()
        {
            Classes = { StyleClasses.Caption, StyleClasses.Muted },
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 300,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        // The detail is cut short where the row is narrower than its words, never drawn under where it is.
        DockPanel named = new() { ClipToBounds = true, Children = { name, detail } };
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { icon, badge.Badge, named, where } };
        return (row, symbol =>
        {
            bool file = symbol.Kind == SymbolRow.FileKind;
            icon.IsVisible = file;
            badge.Show(file ? null : Badge(symbol.Kind));
            if (file)
            {
                icon.DataKey = Explorer.FileIcons.FileKey(symbol.Path);
                icon.ForegroundKey = Explorer.FileIcons.FileBrushKey(symbol.Path);
            }
            ShownWords.Set(where, TextBlock.TextProperty, symbol.Where);
            name.Text = symbol.Name;
            ShownWords.Set(detail, TextBlock.TextProperty, symbol.Detail);
            detail.Margin = new Thickness(symbol.Detail?.Shown.StartsWith(':') == true ? 0 : Gaps.Normal, 0, 0, 0);
            row.Margin = ListRow.Indent(symbol.Depth);
        });
    }

    /// <summary>A kind's letter on its colour, marking a symbol or a kind of type.</summary>
    public static Control KindBadge(string letter, string brush)
    {
        SymbolBadge badge = SymbolBadge.Of(after: 0);
        badge.Show((letter, brush));
        return badge.Badge;
    }

    /// <summary>The letter and colour of a symbol of each kind (the protocol's SymbolKind), a scene's node, a component and
    /// a Markdown heading their own, as every badge has them (<see cref="KindBadges"/>).</summary>
    public static (string Letter, string Brush) Badge(SymbolKind kind) => KindBadges.Of(kind switch
    {
        SymbolRow.NodeKind or SymbolRow.ElementKind => BadgeKind.Node,
        SymbolRow.ComponentKind => BadgeKind.Component,
        SymbolRow.HeadingKind => BadgeKind.Heading,
        SymbolRow.StatementKind or SymbolRow.DirectiveKind => BadgeKind.Keyword,
        _ => KindBadges.Of(kind),
    });
}
