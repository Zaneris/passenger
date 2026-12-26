using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Passenger.App.Navigation;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>The Structure window: the active file's outline (a C# file's types and members, a JSON file's keys, a Godot
/// scene's nodes, a form's components while its design is shown), indented, from where the file's outline comes (<see cref="FileOutline"/>), asked as it is shown and,
/// while it is, following the editor (a moment after typing stops) and choosing the member the caret is in. A click or
/// Enter goes to a member, and moving onto one with the keys goes there too unless it leads out of the file (a scene's
/// script, its connection's handler). The rows are made off the window's thread, the list kept as it is where the outline
/// did not change; a file with none says why.</summary>
public sealed class StructureView : DockPanel
{
    private readonly ListBox list;
    private readonly EmptyState placeholder;
    private readonly EmptyState unoutlined;
    private readonly Debounce settle;
    private Func<(string Path, string Name, TextPosition Caret)?>? source;
    private Func<FileOutline?>? outlineOf;
    private CancellationTokenSource? asking;
    private bool choosing;

    /// <summary>The file whose outline the rows are, from its server; null while they are no file's.</summary>
    private string? outlined;

    private Outline<SymbolRow> outline = Outline<SymbolRow>.Empty;

    /// <summary>Where the rows shown came from, which may hold one chosen whatever the caret's line.</summary>
    private FileOutline? read;

    /// <summary>In the visual tree, as a tool window's content is only while it is open in its place or its own window.</summary>
    private bool shown;

    public StructureView()
    {
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
        };
        ReusedRows.Use(list, SymbolPopup.ReusedRow);
        list.SelectionChanged += (_, _) =>
        {
            if (!choosing && list.SelectedItem is SymbolRow row && list.IsKeyboardFocusWithin && row.Path == outlined && !row.Leads)
            {
                GoToRequested?.Invoke(this, row);
            }
            Chosen?.Invoke(this, list.SelectedItem as SymbolRow);
        };
        list.Tapped += (_, _) => GoToChosen();
        ListKeys.Act(list, new ListActs { Open = GoToChosen, Source = GoToChosen });
        placeholder = new EmptyState(ToolWindowWords.OutlineShownHere);
        placeholder.Offer(AppActions.GoToFile, ActionTitles.GoToFile);
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        unoutlined = new EmptyState { IsVisible = false };
        settle = new Debounce(Editors.TypingPauses.Structure, Refresh);
        ListMenus.Attach(list, () => list.SelectedItem is not SymbolRow chosen ? [] :
        [
            ListMenus.Source(() => GoToRequested?.Invoke(this, chosen)),
            ListMenus.Item(ActionTitles.FindUsages, () => UsagesRequested?.Invoke(this, chosen)),
            ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, chosen.Name))),
        ]);
        Children.Add(new Panel { Children = { list, placeholder, unoutlined } });
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Panel));
    }

    /// <summary>The row chosen changed (a click, the keys, the caret's member), or none is.</summary>
    public event EventHandler<SymbolRow?>? Chosen;

    /// <summary>The file whose outline the rows are, or null.</summary>
    public string? Outlined => outlined;

    /// <summary>A member to go to.</summary>
    public event EventHandler<SymbolRow>? GoToRequested;

    /// <summary>An action its empty state's link asks the window for.</summary>
    public event EventHandler<string>? ActionRequested;

    private void GoToChosen()
    {
        if (list.SelectedItem is SymbolRow row)
        {
            GoToRequested?.Invoke(this, row);
        }
    }

    /// <summary>A member whose usages to find, from its menu.</summary>
    public event EventHandler<SymbolRow>? UsagesRequested;

    public IReadOnlyList<SymbolRow> Rows => list.ItemsSource as IReadOnlyList<SymbolRow> ?? [];

    public SymbolRow? Selected => list.SelectedItem as SymbolRow;

    /// <summary>What the window says over its rows when it lists none: no file is shown, or why the file shown has no
    /// outline.</summary>
    public string? Said => unoutlined.IsVisible ? unoutlined.Text : placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>What the window shows: the active file, its name as shown and the caret's line; and where the active file's
    /// outline comes from, null for a file that has none.</summary>
    public void Follow(Func<(string Path, string Name, TextPosition Caret)?> active, Func<FileOutline?> outline)
    {
        source = active;
        outlineOf = outline;
    }

    /// <summary>The file changed, or a C# file is shown: while the window is shown the outline is asked again once typing
    /// pauses; a hidden one asks as it is shown.</summary>
    public void Invalidate()
    {
        if (shown)
        {
            settle.Restart();
        }
    }

    /// <summary>Another file is active: a shown window asks for its outline at once once it has one (its server has the
    /// file), the pause being for typing's keys; a file its server has yet to connect is asked for once things settle.</summary>
    public void FollowActive()
    {
        if (!shown)
        {
            return;
        }
        if (outlineOf?.Invoke() is not null)
        {
            settle.Stop();
            IdeErrors.Observe(Refresh());
        }
        else
        {
            settle.Restart();
        }
    }

    /// <summary>A file was opened in the language server, or its state changed (the projects loaded): a shown window without
    /// the shown file's outline asks for it, since what it asked before the server had the file found nothing.</summary>
    public void FollowServer()
    {
        if (shown && asking is null && source?.Invoke() is { } now && outlined != now.Path && outlineOf?.Invoke() is not null)
        {
            IdeErrors.Observe(Refresh());
        }
    }

    /// <summary>The caret moved: the member it is in is chosen, without going anywhere.</summary>
    public void FollowCaret()
    {
        if (source?.Invoke() is { } now && now.Path == outlined)
        {
            Choose(read, now.Caret);
        }
    }

    /// <summary>Shown (its stripe button, its action, a layout that has it open), or moved to another place: what it shows
    /// then is the file shown now.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        shown = true;
        IdeErrors.Observe(Refresh());
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        shown = false;
        settle.Stop();
        asking?.Cancel();
        asking = null;
    }

    private async Task Refresh()
    {
        asking?.Cancel();
        asking = null;
        (string Path, string Name, TextPosition Caret)? active = source?.Invoke();
        if (active is not { } now || outlineOf?.Invoke() is not { } file)
        {
            Show(Outline<SymbolRow>.Empty, null, active is { } shownFile ? Refusals.NoOutline(shownFile.Name) : null);
            return;
        }
        CancellationTokenSource mine = asking = new CancellationTokenSource();
        // Held, so a screenshot or a test settles on the outline rather than on the window before it came.
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            Outline<SymbolRow>? before = outlined == now.Path ? outline : null;
            Outline<SymbolRow> made = await file.ReadAsync(now.Path, before, mine.Token);
            if (mine.IsCancellationRequested)
            {
                return;
            }
            Show(made, now.Path, made.Rows.Count == 0 ? ToolWindowWords.NothingToOutline(now.Name) : null);
            read = file;
            Choose(file, source?.Invoke() is { } shown && shown.Path == now.Path ? shown.Caret : now.Caret);
        }
        catch (OperationCanceledException)
        {
            // Asked again since, or hidden.
        }
        catch (LanguageServerFailed failed)
        {
            // The outline shown stands; the next change, or a server started again, asks afresh.
            if (asking == mine && outlined != now.Path)
            {
                Show(Outline<SymbolRow>.Empty, null, failed.Why);
            }
        }
        finally
        {
            if (asking == mine)
            {
                asking = null;
            }
        }
    }

    /// <summary>A file's outline listed (none for <paramref name="path"/> null), the list handed its rows only when they are
    /// not those it has, and why it lists none when it says.</summary>
    private void Show(Outline<SymbolRow> rows, string? path, Words? why)
    {
        outlined = path;
        if (!ReferenceEquals(rows, outline))
        {
            outline = rows;
            list.ItemsSource = rows.Rows;
        }
        unoutlined.Say(why);
        unoutlined.IsVisible = why is not null;
        placeholder.IsVisible = path is null && why is null;
    }

    /// <summary>Chooses the first row that is the one asked for, scrolled into view, going nowhere; none where none is.</summary>
    public void ChooseRow(Func<SymbolRow, bool> which)
    {
        choosing = true;
        int chosen = Rows.ToList().FindIndex(r => which(r));
        list.SelectedIndex = chosen;
        if (chosen >= 0)
        {
            list.ScrollIntoView(chosen);
        }
        choosing = false;
    }

    /// <summary>Chooses the row the outline has chosen (<see cref="FileOutline.Chosen"/>), else the member the caret's line
    /// is in, going nowhere.</summary>
    private void Choose(FileOutline? file, TextPosition caret)
    {
        if (file?.Chosen is { } held)
        {
            ChooseRow(held);
            return;
        }
        choosing = true;
        int chosen = outline.InnermostAt(caret);
        list.SelectedIndex = chosen;
        if (chosen >= 0)
        {
            list.ScrollIntoView(chosen);
        }
        choosing = false;
    }

    /// <summary>The outline as rows, a member's type after its name as Roslyn names it ("Main() : void"), a constructor a
    /// constructor, at the editor's lines of the text the server's lines are of; a row the outline <paramref name="before"/>
    /// has in its place unchanged is that one. Made off the window's thread.</summary>
    public static Outline<SymbolRow> OutlineOf(IReadOnlyList<DocumentSymbol> symbols, string path, ServerLines lines, Outline<SymbolRow>? before = null,
        CancellationToken cancel = default) =>
        Outline<SymbolRow>.Of(symbols, symbol => symbol.Children, (symbol, depth) =>
        {
            TextPosition last = PlaceOf(lines, symbol.Range.End);
            return (Row(symbol, depth, path, lines, last.Line), PlaceOf(lines, symbol.Range.Start), last);
        }, before, cancel);

    /// <summary>Whether a symbol is declared by the <c>namespace</c> keyword on the line its name is on, past the modifiers
    /// before it (<c>export namespace Round</c>, <c>declare namespace Ambient</c>, <c>namespace rec Shop</c>, <c>namespace
    /// global</c>), as a server that names a namespace a module writes it; <c>declare module "shop"</c> is a module.</summary>
    private static bool DeclaredAsNamespace(ServerLines lines, DocumentSymbol symbol)
    {
        int line = PlaceOf(lines, symbol.SelectionRange.Start).Line;
        string[] words = line < lines.Text.LineCount ? lines.Text.GetLineText(line).Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries) : [];
        int at = 0;
        while (at < words.Length && NamespaceModifiers.Contains(words[at]))
        {
            at++;
        }
        if (at >= words.Length || words[at] != "namespace")
        {
            return false;
        }
        at++;
        at += at < words.Length && words[at] == "rec" ? 1 : 0;
        return at < words.Length && words[at].StartsWith(symbol.Name, StringComparison.Ordinal);
    }

    /// <summary>What may stand before a namespace's keyword: TypeScript's export and declare, and the access modifiers a
    /// language writes there.</summary>
    private static readonly HashSet<string> NamespaceModifiers = new(StringComparer.Ordinal) { "export", "declare", "public", "internal", "private" };

    /// <summary>A place the server names, in the editor's lines and columns.</summary>
    private static TextPosition PlaceOf(ServerLines lines, LspPosition at) => lines.Text.GetPosition(lines.OffsetOf(at));

    private static SymbolRow Row(DocumentSymbol symbol, int depth, string path, ServerLines lines, int lastLine)
    {
        string name = symbol.Name;
        string? type = string.IsNullOrEmpty(symbol.Detail) || symbol.Detail == symbol.Name ? null : symbol.Detail;
        int typed = name.LastIndexOf(" : ", StringComparison.Ordinal);
        if (typed > 0)
        {
            type = name[(typed + 3)..];
            name = name[..typed];
        }
        // Roslyn's server gives a constructor a method's kind, its name with no type after it as every method of its has.
        SymbolKind kind = symbol.Kind == SymbolKind.Method && type is null && name.EndsWith(')') && !name.StartsWith('~') ? SymbolKind.Constructor
            // The JSON and YAML servers give an object a module's kind, F#'s server (and TypeScript's) a namespace one too.
            : symbol.Kind == SymbolKind.Module && Web.WebServers.Serving(Languages.Language.ForPath(path)) is { NamesObjects: true } ? SymbolKind.Object
            : symbol.Kind == SymbolKind.Module && DeclaredAsNamespace(lines, symbol) ? SymbolKind.Namespace
            : symbol.Kind;
        return new SymbolRow(name, type is null ? null : Words.Verbatim($": {type}"), null, kind, path,
            lines.Text.GetPosition(lines.OffsetOf(symbol.SelectionRange.Start)), depth, lastLine);
    }
}
