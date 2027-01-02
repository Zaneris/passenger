using Passenger.App.Web;
using Passenger.App.WebForms;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Pages;

namespace Passenger.App.CSharp;

/// <summary>A Web Forms page's directives and server controls, by Passenger's own reading of it (<see cref="PageChecks"/>): completion
/// lists them ahead of HTML's own, in one list, and the hover card tells a control's, a property's or an event's declaration.
/// Anywhere else in a page it passes to HTML's server.</summary>
internal sealed partial class PageAssist(AssistContext context, CodeCompletion completion, CodeNavigation navigation, CodeActions actions, XamlAssist xaml) : LanguageAssist, INamesCode
{
    /// <summary>The session's reading of the open pages.</summary>
    public Func<PageChecks?>? Checks { get; set; }

    /// <summary>Where HTML's server answers for the page, its triggers and names open the list; where it doesn't, or for a handler, a
    /// directive's and a tag's own do.</summary>
    public override bool Typed(string text)
    {
        if (context.Editors.Active is not { } shown || !PageChecks.IsPage(shown))
        {
            return false;
        }
        TextSnapshot page = shown.Text.Snapshot;
        int caret = context.Caret;
        if (IsBinding(page, caret))
        {
            OpenOnName(context, completion, text, text is "\"" or ".");
            return true;
        }
        if (IsInCode(shown, page, caret))
        {
            OpenOnName(context, completion, text, text is ".");
            return true;
        }
        if (context.WebCurrent is { Serving: true })
        {
            return false;
        }
        if (IsInTag(page, caret))
        {
            OpenOnName(context, completion, text, text is "<" or ":" or "\"" or "'" or "@" or "-");
        }
        return true;
    }

    /// <summary>Whether a data binding's name is written at a place, in either language (<see cref="PageBinding"/>).</summary>
    private static bool IsBinding(TextSnapshot page, int caret)
    {
        const int Reach = 512;
        int from = Math.Max(0, caret - Reach);
        return PageBinding.IsNaming(page.GetText(from, caret - from));
    }

    /// <summary>Whether a tag or a directive is begun before a place and not ended, by the text near it.</summary>
    private static bool IsInTag(TextSnapshot page, int caret)
    {
        const int Reach = 4096;
        int from = Math.Max(0, caret - Reach);
        string before = page.GetText(from, caret - from);
        return before.LastIndexOf('<') > before.LastIndexOf('>');
    }

    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.Editors.Active is not { } shown || !PageChecks.IsPage(shown) || Checks?.Invoke() is not { } checks)
        {
            return false;
        }
        bool binding = IsBinding(shown.Text.Snapshot, context.Caret);
        if (!binding && IsInCode(shown, shown.Text.Snapshot, context.Caret))
        {
            return await CompleteCodeAsync(checks, shown, trigger, incomplete);
        }
        if (!binding && context.WebCurrent is { Lsp: { } lsp } web)
        {
            await completion.ServerListAsync(lsp, trigger, incomplete, web, async (_, _, cancel) => await ItemsAsync(checks, shown, cancel) is { } found
                ? new CodeCompletion.OwnItems(found.Start, found.Items, RestOfName(shown.Text.Snapshot, context.Caret)) { WordCharacters = found.Characters } : null,
                async cancel =>
                {
                    if (await ItemsAsync(checks, shown, cancel) is not { Alone: true } own || cancel.IsCancellationRequested)
                    {
                        return false;
                    }
                    Open(own);
                    return true;
                });
            return true;
        }
        CancellationTokenSource asked = completion.Asking();
        TextSnapshot text = shown.Text.Snapshot;
        try
        {
            Offered? own = await ItemsAsync(checks, shown, asked.Token);
            if (await OvertakenAsync(context, shown, text, asked, trigger, incomplete) is { } overtaken)
            {
                return overtaken;
            }
            if (own is null)
            {
                completion.Close();
                return true;
            }
            Open(own);
        }
        catch (OperationCanceledException)
        {
            // Typed on: the list is asked for again.
        }
        return true;
    }

    /// <summary>The method the list open offers to make, by its item; null for a list that makes none.</summary>
    private (CompletionItem Item, XamlFix Fix)? creates;

    /// <summary>What of a name stands after the caret, which an item chosen for the name takes with it: never what HTML's server would replace
    /// there for an item of its own.</summary>
    private static string RestOfName(TextSnapshot page, int caret)
    {
        int end = caret;
        while (end < page.Length && MarkupNames.IsNameChar(page[end]))
        {
            end++;
        }
        return page.GetText(caret, end - caret);
    }

    private void Open(Offered own)
    {
        creates = own.Creates is { } fix ? (own.Items[0], fix) : null;
        completion.Open(new CodeCompletion.Completion(own.Items, own.Start, [], false) { WordCharacters = own.Characters, Own = this });
    }

    /// <summary>An item of Passenger's own list written; an event's new method is made in the page's code too, the person staying in the
    /// page.</summary>
    public override void Commit(CompletionItem item, int start)
    {
        WriteOver(context, completion, TextRange.FromBounds(start, Math.Max(start, context.Caret)), item.InsertText ?? item.Label, item.InsertTextFormat == InsertTextFormat.Snippet, item.Reopens);
        if (creates is { } made && made.Item == item)
        {
            IdeErrors.Observe(CreateAsync(made.Fix));
        }
    }

    /// <summary>The declaration of what an item of Passenger's own list names, a new method's as it is made.</summary>
    public override bool Describe(CompletionItem item, IHoverCard card)
    {
        if (creates is { Fix.Detail: { } signature } made && made.Item == item)
        {
            card.AddCode(signature, Languages.Language.CSharp);
            return true;
        }
        if (item.Documentation is not { } declared)
        {
            return base.Describe(item, card);
        }
        card.AddHover(new Hover { Contents = declared });
        return true;
    }

    private async Task CreateAsync(XamlFix fix)
    {
        RefactorOutcome made = await MadeAsync(fix);
        context.Say(made.Problem ?? made.Said);
    }

    /// <summary>A method made in the page's code, and where it is, to go to.</summary>
    private async Task<RefactorOutcome> MadeAsync(XamlFix fix)
    {
        string before = context.ReadOpenOrDisk(fix.Path);
        if (await actions.ApplyFileChangesAsync(fix.Worded, [new XamlFileChange(fix.Path, fix.Edits)]) is { } refused)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(fix.Worded, refused));
        }
        TextSnapshot after = TextSnapshot.From(context.ReadOpenOrDisk(fix.Path));
        // Its empty line, between its braces.
        TextEdit method = fix.Edits(before).MaxBy(e => e.Text.Length)!;
        int opens = after.ToString().IndexOf(method.Text.Trim()[..method.Text.Trim().IndexOf('\n')], StringComparison.Ordinal);
        LspPosition body = ServerPlaces.ServerPositionOf(after, new TextPosition(after.GetLineFromOffset(Math.Max(0, opens)) + 2, 0));
        return new RefactorOutcome(fix.Worded, null, [new RefactoredFile(fix.Path, RefactoredChange.Changed, [])], []) { GoesTo = (fix.Path, body) };
    }

    /// <summary>The fixes of the problems marked on the line of a place, made in the page's code, and on the page's directive the designer
    /// file it lacks.</summary>
    public override IReadOnlyList<EditorFix> Fixes(OpenDocument document, int offset)
    {
        if (!PageChecks.IsPage(document) || Checks?.Invoke() is not { } checks)
        {
            return [];
        }
        TextSnapshot text = document.Text.Snapshot;
        int line = text.GetLineFromOffset(Math.Clamp(offset, 0, text.Length));
        List<EditorFix> fixes = [.. checks.ProblemsOf(document).Where(p => p.Range.End <= text.Length && text.GetLineFromOffset(p.Range.Start) == line)
            .SelectMany(p => p.Fixes.Select(f => new EditorFix(f.Worded, f.Detail ?? Words.Verbatim(string.Empty), p.Range, string.Empty) { Elsewhere = (_, _) => MadeAsync(f) }))];
        // Made where asked for alone: a page may do without one, its fields its own code's.
        if (checks.LatestOf(document) is { Lacking: { } lacking } read && read.Page.DirectiveAt(offset) is { } directive && directive == read.Page.Main)
        {
            Words title = PageWords.CreateDesignerFix(file: Words.Verbatim(Path.GetFileName(lacking.Path)));
            fixes.Add(new EditorFix(title, Words.Verbatim(string.Empty), new TextRange(directive.Start, 0), string.Empty)
            {
                Elsewhere = async (_, _) => await actions.ApplyFileChangesAsync(title, [new XamlFileChange(lacking.Path, null, lacking.Text)]) is { } refused
                    ? RefactorOutcome.Refused(Refusals.NotApplied(title, refused)) : new RefactorOutcome(title, null, [new RefactoredFile(lacking.Path, RefactoredChange.Created, [])], []),
            });
        }
        return [.. fixes.Select(fix => fix with { Again = now => now == text ? fix : null })];
    }

    public override async Task ReadyAsync(OpenDocument document)
    {
        if (PageChecks.IsPage(document) && Checks?.Invoke() is { } checks)
        {
            await checks.ReadAsync(document);
        }
    }

    /// <summary>What Passenger offers at a place of a page (<see cref="PageItems"/>), as the list takes it.</summary>
    private sealed record Offered(int Start, IReadOnlyList<CompletionItem> Items, string Characters, bool Alone, XamlFix? Creates);

    /// <summary>What goes at the caret of a page as it stands, once it is read; null for nothing of Passenger's own.</summary>
    private async Task<Offered?> ItemsAsync(PageChecks checks, OpenDocument document, CancellationToken cancel)
    {
        int caret = context.Caret;
        TextSnapshot asked = document.Text.Snapshot;
        if (await checks.ReadAsync(document) is not { } read || cancel.IsCancellationRequested || document.Text.Snapshot != asked)
        {
            return null;
        }
        PageItems? found = await BackgroundWork.Run(() => IsBinding(asked, caret) ? read.Controls is { } controls ? PageBinding.At(read.Page, caret, controls) : null : PageItems.At(read.Page, caret, read.Controls, extension => PageChecks.FilesOf(read.Root, extension)), cancel);
        return found is null ? null : new Offered(found.Start, [.. found.Items.Select((item, i) => Item(item, i == 0 && found.Creates is { } made ? PageWords.NewIn(file: Words.Verbatim(Path.GetFileName(made.Path))) : null))], found.WordCharacters, found.Alone, found.Creates);
    }

    /// <summary>An item as the list shows it, before HTML's own, with what is said of it in place of its own detail.</summary>
    private static CompletionItem Item(PageItem item, Words? said) => new()
    {
        Label = item.Label,
        Kind = item.Kind switch
        {
            PageItemKind.Directive => CompletionItemKind.Keyword,
            PageItemKind.Control => CompletionItemKind.Class,
            PageItemKind.Event => CompletionItemKind.Event,
            PageItemKind.Handler => CompletionItemKind.Method,
            PageItemKind.Value => CompletionItemKind.EnumMember,
            PageItemKind.File => CompletionItemKind.File,
            PageItemKind.Namespace => CompletionItemKind.Module,
            _ => CompletionItemKind.Property,
        },
        // On its row alone where the card tells its declaration, which says as much.
        LabelDetails = item is { Detail: { } beside, Code: not null } ? new CompletionItemLabelDetails(null, beside) : null,
        Said = said ?? (item is { Detail: { } detail, Code: null } ? Words.Verbatim(detail) : null),
        Documentation = item.Code is { } code ? System.Text.Json.JsonSerializer.SerializeToElement(new { kind = "markdown", value = $"```csharp\n{code}\n```" }) : null,
        // What makes a new method comes first.
        SortText = (said is null ? "!" : "!!") + item.Label,
        InsertText = item.Writes ?? item.Label,
        Reopens = item.Reopens,
        InsertTextFormat = item.Writes is null ? InsertTextFormat.PlainText : InsertTextFormat.Snippet,
    };

    /// <summary>Go to Declaration from a page's own names (<see cref="PageNavigation"/>); from any other place HTML's server answers.</summary>
    public override Task<Action?> DefinitionAsync(int offset) => GoToDeclarationAsync(context, navigation, offset);

    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (!PageChecks.IsPage(document) || Checks?.Invoke() is not { } checks || await checks.ReadAsync(document) is not { } read)
        {
            return null;
        }
        if (read.Code is { } code && await code.SymbolAsync(context, offset) is ({ } named, _))
        {
            return await DeclaredInCodeAsync(document, read, named);
        }
        if (await BackgroundWork.Run(() => PageNavigation.At(read.Page, offset, read.Controls, document.Path, read.Root, File.Exists)) is not { Targets: [{ } target, ..] })
        {
            return null;
        }
        ((string Path, TextPosition Position)? place, Words? said) = target.Path is { } file ? ((file, new TextPosition(0, 0)), null)
            : target.Place is { } own ? ((own.Path, ServerPlaces.PositionOf(context.Editors, own.Path, new LspPosition(own.Line, own.Column))), null)
            : await xaml.TypePlaceAsync(target.Type!, target.Member, read.Controls!.Types.AssemblyName, document.Path);
        return place is { } reached ? new Declared(Declared.Served([reached], ServerPlaces.Texts(context.Editors)), Refusals.NoDeclaration) : new Declared([], said ?? Refusals.NoDeclaration);
    }

    /// <summary>Where a control's field is declared in the code written for a page of a web site of no project file.</summary>
    public Func<string, string, SourcePlace?>? FieldOf { get; set; }

    /// <summary>The session's reading of the open views of .NET Framework's Razor, whose C# names the folder's as a page's does.</summary>
    public Func<ViewChecks?>? Views { get; set; }

    private async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextRange> Uses)>> UsedInViewsAsync(string name, string id, Func<string, TextSnapshot?>? held) =>
        Views?.Invoke() is { } views ? await views.UsesAsync(name, id, held) : [];

    /// <summary>Whether a page or a view of the folder may name what a C# file declares.</summary>
    internal bool MayUseCodeOf(OpenDocument document) => document.Language == Languages.Language.CSharp && (Checks?.Invoke()?.Pages.Count > 0 || Views?.Invoke()?.Views.Count > 0);

    /// <summary>Where the folder's pages name a C# symbol the server named; none for one the folder's code or a library's doesn't declare.</summary>
    internal async Task<IReadOnlyList<LspLocation>> CodeUsesAsync(Roslyn.Extension.NamedSymbol? named)
    {
        if (named?.Id is not { } id || PageSymbol.Of(id) is not { } symbol || Checks?.Invoke() is not { } checks)
        {
            return [];
        }
        return [.. (await checks.UsesAsync(symbol, id, named.Path is { } declared ? [declared] : null)).Concat(await UsedInViewsAsync(symbol.Name, id, null)).SelectMany(file =>
        {
            ServerLines lines = ServerLines.Of(file.Text);
            string uri = DocumentUris.FromPath(file.Path);
            return file.Uses.Select(use => new LspLocation(uri, lines.RangeOf(use)));
        }), .. await context.Languages.Views.ActionUsesAsync(named)];
    }

    /// <summary>The edits the folder's pages take as a symbol its code declares is renamed: a method an event is given, a control's field,
    /// a control's property or the page's class, each open page's in its text as the rename's request found it.</summary>
    internal async Task<IReadOnlyList<(string Path, IReadOnlyList<LspTextEdit> Edits)>> CodeRenameAsync(Roslyn.Extension.NamedSymbol named, string name, Asked? asked)
    {
        if (named is not { Id: { } id, Path: not null } || PageSymbol.Of(id) is not { } symbol || Checks?.Invoke() is not { } checks)
        {
            return [];
        }
        Dictionary<string, TextSnapshot> held = HeldBy(asked);
        return [.. (await checks.UsesAsync(symbol, id, [named.Path], held.GetValueOrDefault)).Concat(await UsedInViewsAsync(symbol.Name, id, held.GetValueOrDefault)).Select(file =>
        {
            ServerLines lines = ServerLines.Of(file.Text);
            return (file.Path, (IReadOnlyList<LspTextEdit>)[.. file.Uses.Select(use => new LspTextEdit(lines.RangeOf(use), name))]);
        })];
    }

    /// <summary>The open files' texts as a change's request found them.</summary>
    private static Dictionary<string, TextSnapshot> HeldBy(Asked? asked)
    {
        Dictionary<string, TextSnapshot> held = new(PathNames.Comparer);
        foreach ((OpenDocument document, ChangeTracker tracker) in asked?.Trackers ?? new Dictionary<OpenDocument, ChangeTracker>())
        {
            held[document.Path] = tracker.Snapshot;
        }
        return held;
    }

    /// <summary>A type's move to another namespace with what the folder's pages, views and sites' configurations write of it
    /// (<see cref="PageMoves"/>), each open one's in its text as the move's request found it, and the uses of it they are left with.</summary>
    internal async Task<Roslyn.Extension.Refactored> WithPagesAsync(Roslyn.Extension.Refactored made, Asked asked)
    {
        if (made.Moved is not { } moved || Checks?.Invoke() is not { } checks)
        {
            return made;
        }
        Func<string, TextSnapshot?> held = HeldBy(asked).GetValueOrDefault;
        PageSymbol type = new('T', moved.From.Length > 0 ? $"{moved.From}.{moved.Name}" : moved.Name, moved.Name);
        Dictionary<string, (TextSnapshot Text, IReadOnlyList<TextRange> Uses)> naming = new(PathNames.Comparer);
        foreach ((string path, TextSnapshot text, IReadOnlyList<TextRange> uses) in (await checks.UsesAsync(type, moved.Id, [.. made.Changes.Select(c => c.Path)], held)).Concat(await UsedInViewsAsync(type.Name, moved.Id, held)))
        {
            naming[path] = (text, uses);
        }
        List<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits)> written = [];
        if (moved.Gone)
        {
            (IReadOnlyList<(string Path, TextSnapshot Text)> pages, IReadOnlyList<(string Path, TextSnapshot Text)> configurations) = await checks.NamingAsync(moved.From, held);
            foreach ((string path, TextSnapshot text) in pages.Concat(Views?.Invoke() is { } views ? await views.NamingAsync(moved.From, held) : []))
            {
                naming.TryAdd(path, (text, []));
            }
            written.AddRange(configurations.Select(c => (c.Path, c.Text, PageMoves.OfConfiguration(c.Text.ToString(), moved.From, moved.To))));
        }
        List<Roslyn.Extension.UseLeft> left = [.. made.Left ?? []];
        foreach ((string path, (TextSnapshot text, IReadOnlyList<TextRange> uses)) in naming.OrderBy(n => n.Key, StringComparer.Ordinal))
        {
            string code = text.ToString();
            Languages.Language language = Languages.Language.ForPath(path);
            PageMoves.Moved page = language == Languages.Language.RazorView ? PageMoves.OfView(code, uses, moved.From, moved.To, moved.Gone, () => context.Languages.Views.ImportOf(code, moved.To))
                : PageMoves.OfPage(code, uses, moved.From, moved.To, moved.Gone, () => ImportOf(code, moved.To) is var import && language == Languages.Language.WebHandler ? (import.At, $"using {moved.To};") : import);
            written.Add((path, text, page.Edits));
            left.AddRange(page.Left.Select(use => LeftAt(path, ServerLines.Of(text), use, moved.Name)));
        }
        return made with
        {
            Changes = [.. made.Changes, .. written.Where(f => f.Edits.Count > 0).Select(f => ChangeOf(f.Path, ServerLines.Of(f.Text), f.Edits))],
            Left = left.Count > 0 ? left : null,
        };
    }

    /// <summary>A file's edits as a refactoring's answer has them.</summary>
    internal static Roslyn.Extension.FileChange ChangeOf(string path, ServerLines lines, IReadOnlyList<TextEdit> edits) =>
        new(path, false, [.. edits.Select(e => new Roslyn.Extension.Edit(PlaceOf(lines.PositionOf(e.Start)), PlaceOf(lines.PositionOf(e.End)), e.Text))]);

    private static Roslyn.Extension.Place PlaceOf(LspPosition at) => new(at.Line, at.Character);

    /// <summary>A use of a type moved to another namespace that a file is left with.</summary>
    internal static Roslyn.Extension.UseLeft LeftAt(string path, ServerLines lines, TextRange use, string type) =>
        new(path, PlaceOf(lines.PositionOf(use.Start)), Roslyn.Extension.Wordings.MovedUseLeft(type));

    /// <summary>Find Usages of what a page names of its code, as it is found from its declaration there.</summary>
    public override async Task<bool> UsagesAsync(int offset, bool inPopup) =>
        context.Editors.Active is { } shown && PageChecks.IsPage(shown) && await xaml.ShowNamedUsesAsync(this, shown, offset, inPopup);

    /// <summary>Rename of what a page names of its code, from its declaration there: its C#, and every page that names it.</summary>
    public override bool Rename(int caret)
    {
        if (context.Editors.Active is not { } shown || !PageChecks.IsPage(shown) || Checks?.Invoke() is not { } checks)
        {
            return false;
        }
        // A page read as it stands tells at once what is HTML's own to rename; one yet to be is asked.
        if (checks.LatestOf(shown) is { } read && !IsIn(read, caret) && ControlAt(shown, read, caret) is null && PageNavigation.At(read.Page, caret, read.Controls, shown.Path, read.Root, _ => false) is null)
        {
            return false;
        }
        IdeErrors.Observe(actions.AskNamedRenameAsync(this, shown, caret, PageWords.RenamesWhat));
        return true;
    }

    /// <summary>The control whose ID a place in a page of a web site of no project file names, whose field ASP.NET writes; null for any other.</summary>
    private (string Name, int Start, SourcePlace Declared)? ControlAt(OpenDocument document, PageRead read, int offset) =>
        read.Page.TagAt(offset) is { RunsAtServer: true } tag && tag.Attributes.FirstOrDefault(a => a.Name.Equals("ID", StringComparison.OrdinalIgnoreCase) && a.ValueStart <= offset && offset <= a.ValueEnd) is { Value: { Length: > 0 } id } named
            && FieldOf?.Invoke(document.Path, id) is { } field ? (id, named.ValueStart, field) : null;

    public (int At, string Line) ImportOf(string text, string name) => (PageFile.Read(text).Main is { } main && text.IndexOf('\n', main.End) is >= 0 and int ends ? ends + 1 : 0, $"<%@ Import Namespace=\"{name}\" %>");

    public async Task<ServedCode?> CodeAsync(OpenDocument document) => Checks?.Invoke() is { } checks && await checks.ReadAsync(document) is { } read ? read.Code : null;

    public async Task<(string Name, int Start, SourcePlace Declared)?> NamedAtAsync(OpenDocument document, int offset)
    {
        if (Checks?.Invoke() is not { } checks || await checks.ReadAsync(document) is not { } read)
        {
            return null;
        }
        if (IsIn(read, offset))
        {
            return await read.Code!.NamedAsync(context, offset);
        }
        if (ControlAt(document, read, offset) is { } control)
        {
            return control;
        }
        return await BackgroundWork.Run(() => PageNavigation.At(read.Page, offset, read.Controls, document.Path, read.Root, File.Exists)) is { } symbol && XamlAssist.DeclarationOf(symbol) is { } declared
            ? (symbol.Name, symbol.Range.End - symbol.Name.Length, declared) : null;
    }

    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (!PageChecks.IsPage(document) || Checks?.Invoke() is not { } checks || await checks.ReadAsync(document) is not { Controls: { } controls } read)
        {
            return false;
        }
        if (IsIn(read, offset))
        {
            if (await read.Code!.CardAsync(context, offset) is { } described && !cancel.IsCancellationRequested)
            {
                card.AddHover(described);
            }
            return true;
        }
        if (PageNamed.At(read.Page, offset, controls) is not { } named)
        {
            return false;
        }
        cancel.ThrowIfCancellationRequested();
        if (named.Code is { } code)
        {
            card.AddCode(Words.Verbatim(code), Languages.Language.CSharp);
        }
        if (named.Said is { } said)
        {
            card.AddText(said);
        }
        if (named.Type?.Origin.AssemblyName is { } assembly && read.Project!.LastBuilds.TryGetValue(assembly, out DateTime built))
        {
            card.AddText(PageWords.AsLastBuilt(assembly: Words.Verbatim(assembly), when: Moments.Words(built)));
        }
        return true;
    }
}
