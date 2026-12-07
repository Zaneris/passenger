using Avalonia;
using Avalonia.Controls;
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
public sealed record SymbolRow(string Name, Words? Detail, Words? Where, SymbolKind Kind, string Path, TextPosition Position, int Depth = 0, int? EndLine = null)
{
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

    /// <summary>A kind in words: its name first, as a screen reader says it after a row's name, then the shorter words a
    /// person types for it in an outline's search (<c>ctor</c>, <c>prop</c>), Passenger's own kinds by what they are.</summary>
    public static IReadOnlyList<string> KindWords(SymbolKind kind) => kind switch
    {
        FileKind => ["file"],
        NodeKind => ["node"],
        HeadingKind => ["heading"],
        ComponentKind => ["component"],
        ElementKind => ["element"],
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
/// <see cref="LanguageServerFailed"/>, whose message the popup shows.</summary>
public sealed class SymbolPopup : SearchPopup<SymbolRow>
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(120);

    private readonly Func<string, CancellationToken, Task<IReadOnlyList<SymbolRow>>> search;
    private readonly Debounce typing;
    private readonly Func<Words>? nothingYet;
    private CancellationTokenSource? asking;

    /// <param name="initial">Which of the first rows to choose before anything is typed (the caret's member), given here so
    /// a search that answers at once chooses it too.</param>
    /// <param name="width">How wide it is, a step of the popups' scale: wide for the files and places of a solution, less for
    /// a file's own few (a navigation bar's list).</param>
    /// <param name="nothingYet">What it says with nothing typed and nothing to list (Recent Files with no other file), else Nothing matches.</param>
    public SymbolPopup(Words title, Words placeholder, Func<string, CancellationToken, Task<IReadOnlyList<SymbolRow>>> search, string? initialQuery = null,
        (Words Label, bool Checked)? option = null, Func<IReadOnlyList<SymbolRow>, int>? initial = null, double width = PopupFrame.Wide, Func<Words>? nothingYet = null)
        : base(title, placeholder, width, initialQuery, option)
    {
        this.search = search;
        this.nothingYet = nothingYet;
        Initial = initial;
        typing = new Debounce(Pause, Refresh);
        IdeErrors.Observe(Refresh());
    }

    /// <summary>The popup's switch turned, before it asks again; its search reads what it is now.</summary>
    public event EventHandler<bool>? OptionChanged;

    /// <summary>The answer to the query as it now is is in.</summary>
    public bool IsSettled { get; private set; }

    /// <summary>Which of the first rows to choose (the caret's member), before anything is typed.</summary>
    public Func<IReadOnlyList<SymbolRow>, int>? Initial { get; }

    protected override void QueryChanged() => typing.Restart();

    protected override void OptionTurned()
    {
        OptionChanged?.Invoke(this, IsOptionChecked);
        IdeErrors.Observe(Refresh());
    }

    protected override Control Row() => ReusedRow();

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
            Show(found, Query.Trim().Length == 0 && nothingYet is { } yet ? yet() : SharedWords.NothingMatches, Initial is { } initial && Query.Length == 0 ? initial(found) : 0);
            IsSettled = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (LanguageServerFailed failed)
        {
            Say(failed.Said);
            IsSettled = true;
        }
        finally
        {
            BackgroundWork.End();
        }
    }

    /// <summary>A symbol's row as every symbol list draws it, made once for a list's container and showing each symbol it
    /// is handed: its badge (a file's icon for a file), its name and type, where it is.</summary>
    public static Control ReusedRow()
    {
        RowIcon icon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        Border badge = Tags.Kind(out TextBlock letter);
        badge.Margin = new Thickness(0, 0, Gaps.Small, 0);
        TextBlock where = ListRow.DetailText();
        where.MaxWidth = 260;
        TextBlock name = new() { [DockPanel.DockProperty] = Dock.Left, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        // A member's type follows its name close, as "Sum(int): decimal"; a container stands apart.
        TextBlock detail = new()
        {
            Classes = { StyleClasses.Caption },
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 300,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        // The detail is cut short where the row is narrower than its words, never drawn under where it is.
        DockPanel named = new() { ClipToBounds = true, Children = { name, detail } };
        DockPanel row = new() { Height = ListRow.Height, Children = { where, icon, badge, named } };
        return row.Showing<SymbolRow>(symbol =>
        {
            bool file = symbol.Kind == SymbolRow.FileKind;
            icon.IsVisible = file;
            badge.IsVisible = !file;
            if (file)
            {
                icon.DataKey = Explorer.FileIcons.FileKey(symbol.Path);
                icon.ForegroundKey = Explorer.FileIcons.FileBrushKey(symbol.Path);
            }
            else
            {
                (string kind, string brush) = Badge(symbol.Kind);
                letter.Text = kind;
                badge.Background = InfoCard.Brush(brush);
            }
            ShownWords.Set(where, TextBlock.TextProperty, symbol.Where);
            where.Foreground = InfoCard.Brush(TokenKeys.TextMuted);
            name.Text = symbol.Name;
            ShownWords.Set(detail, TextBlock.TextProperty, symbol.Detail);
            detail.Foreground = InfoCard.Brush(TokenKeys.TextMuted);
            detail.Margin = new Thickness(symbol.Detail?.Shown.StartsWith(':') == true ? 0 : Gaps.Normal, 0, 0, 0);
            row.Margin = ListRow.Indent(symbol.Depth);
        });
    }

    /// <summary>A kind's letter on its colour, marking a symbol or a kind of type.</summary>
    public static Control KindBadge(string letter, string brush)
    {
        Border badge = Tags.Kind(out TextBlock shown);
        shown.Text = letter;
        badge.Background = InfoCard.Brush(brush);
        return badge;
    }

    /// <summary>The letter and colour of a symbol of each kind (the protocol's SymbolKind), a Godot node's and a Markdown
    /// heading's their own, as every badge has them (<see cref="KindBadges"/>).</summary>
    public static (string Letter, string Brush) Badge(SymbolKind kind) => KindBadges.Of(kind switch
    {
        SymbolRow.NodeKind or SymbolRow.ComponentKind or SymbolRow.ElementKind => BadgeKind.Node,
        SymbolRow.HeadingKind => BadgeKind.Heading,
        _ => KindBadges.Of(kind),
    });
}
