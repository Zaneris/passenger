using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.Navigation;
using Passenger.App.Web;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>Completion as you type: the list a language makes for the caret (its server's, or its own), narrowed as the
/// name is typed, the chosen item's documentation beside it, and the item put in on Enter, Tab or a commit character;
/// with it the live and postfix templates, Surround With and Complete Current Statement.</summary>
internal sealed partial class CodeCompletion
{
    private readonly AssistContext context;
    private readonly PopupPlacement popups;
    private readonly CompletionPopup completion = new();
    private readonly ListHearing hearing;
    private readonly InfoCard itemCard;
    private readonly Dictionary<CompletionItem, LiveTemplate> templatesOffered = [];
    private readonly Dictionary<CompletionItem, (PostfixTemplate Template, PostfixTarget Target)> postfixOffered = [];

    /// <summary>The templates and scope the live templates offered were made for: a list asked again where both stand
    /// offers the items made before.</summary>
    private (TemplateSet Set, TemplateScope Scope)? templatesFor;
    private CancellationTokenSource? completing;
    private CancellationTokenSource? describing;
    private Completion? open;

    /// <summary>Whether the keys are moving the choice (Up, Down, Page Up, Page Down), which a screen reader is told at once.</summary>
    private bool moving;

    /// <summary>The item whose documentation was asked for (<see cref="SayDocumentation"/>), told as its card comes, however
    /// the list was answered again meanwhile.</summary>
    private CompletionItem? documentationAsked;

    public CodeCompletion(AssistContext context, PopupPlacement popups)
    {
        this.context = context;
        this.popups = popups;
        hearing = new ListHearing(popups, completion, () => completion.IsVisible ? completion.Rows.Count : 0);
        itemCard = new InfoCard(AssistWords.Documentation, context.Browse);
        popups.Add(completion);
        popups.Add(itemCard, Close);
        tabWaited = new Debounce(Waits.Of(TabWaits), () =>
        {
            Close();
            return Task.CompletedTask;
        });
        ListKeys.Act(completion.List, new ListActs { Open = () => IdeErrors.Observe(Commit()) });
        completion.SelectedChanged += (_, _) =>
        {
            // A list opening says its choice as it shows (ShowRows).
            if (completion.IsVisible)
            {
                TellChosen(opening: false);
            }
            if (completion.Selected is null)
            {
                // Filtered to no row: no item to describe.
                popups.HideBeside(itemCard);
            }
            IdeErrors.Observe(DescribeSelected());
        };
        completion.Swatch = item => open?.Own?.Swatch(item);
        completion.Filters.Changed += (_, _) => Filter();
        // The language and the look, by the editors: the list itself is told of a look at each layer it is put on, as placing does.
        ShownWords.Follow(context.Editors, PlaceSoon);
        Tokens.Follow(context.Editors, PlaceSoon);
        // The editor moves under an open list as a bar over it comes or goes (a file's found to have no outline), or by a look.
        completion.LayoutUpdated += (_, _) =>
        {
            if (EditorsPlace != placedBy)
            {
                PlaceSoon();
            }
        };
    }

    /// <summary>Where the editor stood in its window as the open list was last placed.</summary>
    private Point? placedBy;

    /// <summary>Where the editor stands in its window, one place whichever layer the list is on.</summary>
    private Point? EditorsPlace => TopLevel.GetTopLevel(Editor) is { } window ? Editor.TranslatePoint(default, window) : null;

    /// <summary>Whether the open list is about to be placed again.</summary>
    private bool placing;

    /// <summary>The open list placed again, its chosen item described again, by its rows' size and its line's place in the
    /// language, the look and the window as they now stand: once what is under way is done, a layout among it, since
    /// placing lays out.</summary>
    private void PlaceSoon()
    {
        if (placing || !completion.IsVisible)
        {
            return;
        }
        placing = true;
        UiThread.Post(() =>
        {
            placing = false;
            if (completion.IsVisible && filtered is { } shown)
            {
                PlaceAt(shown.List.Start);
                IdeErrors.Observe(DescribeSelected());
            }
        });
    }

    /// <summary>The list placed under its line, by where the editor stands now.</summary>
    private void PlaceAt(int start)
    {
        placedBy = EditorsPlace;
        completion.Within(popups.Widest);
        popups.Place(completion, start, above: false);
    }

    /// <summary>The list opened over the caret.</summary>
    public event EventHandler? Opened;

    /// <summary>The list closed, however it closed: what a language kept of it goes.</summary>
    public event EventHandler? Closed;

    private CodeEditor Editor => context.Editor;

    public bool IsOpen => completion.IsVisible;

    /// <summary>What the card beside the completion list says about the chosen item while it shows, null otherwise.</summary>
    public string? ItemDocumentation => itemCard.IsVisible ? itemCard.Text : null;

    /// <summary>The card beside the completion list while it shows.</summary>
    public Border? ItemCard => itemCard.IsVisible ? itemCard : null;

    /// <summary>Where the completion list and the card beside it lie in their window, as last laid out, while the card shows.</summary>
    public (Rect List, Rect Card)? ItemCardPlace =>
        itemCard.IsVisible && completion.IsVisible && TopLevel.GetTopLevel(itemCard) is { } window
        && completion.TranslatePoint(default, window) is { } list && itemCard.TranslatePoint(default, window) is { } card
            ? (new Rect(list, completion.Bounds.Size), new Rect(card, itemCard.Bounds.Size))
            : null;

    /// <summary>Where the completion list lies in its window, as last laid out, while it shows.</summary>
    public Rect? Place =>
        completion.IsVisible && TopLevel.GetTopLevel(completion) is { } window && completion.TranslatePoint(default, window) is { } at
            ? new Rect(at, completion.Bounds.Size)
            : null;

    /// <summary>The completion list's labels, in order, while it shows.</summary>
    public IReadOnlyList<string> Labels => completion.IsVisible ? [.. completion.Rows.Select(r => r.Item.Label)] : [];

    /// <summary>The completion list's rows, in order, each with the detail it shows on its right, while it shows.</summary>
    public IReadOnlyList<(string Label, string Detail)> Details => completion.IsVisible ? [.. completion.Rows.Select(r => (r.Item.Label, r.Detail))] : [];

    /// <summary>The completion list's rows, in order, each with its badge's letter, while it shows.</summary>
    public IReadOnlyList<(string Label, string Letter)> Badges => completion.IsVisible ? [.. completion.Rows.Select(r => (r.Item.Label, r.Letter))] : [];

    /// <summary>The filters by the kind of member shown under the list's rows, by their names, while it shows.</summary>
    public IReadOnlyList<string> FilterNames => completion.IsVisible && completion.Filters.IsVisible
        ? [.. MemberKindsOf.All.Where(k => completion.Filters.Offered.HasFlag(k)).Select(k => MemberKindsOf.Named(k).English)]
        : [];

    /// <summary>Turns a filter by the kind of member on or off, where the open list offers it; false where it does not.</summary>
    public bool ToggleFilter(MemberKinds kind) => completion.IsVisible && completion.Filters.Toggle(kind);

    /// <summary>Why a filter by the kind of member can't be turned on or off now; null where the open list offers it.</summary>
    public Words? WhyNotFilter(MemberKinds kind) => completion.IsVisible && completion.Filters.IsVisible && completion.Filters.Offered.HasFlag(kind) ? null : Refusals.NoMembersListed;

    /// <summary>The filter of the kind of member it names.</summary>
    public Avalonia.Controls.Primitives.ToggleButton Filter(string named) => completion.Filters.Of(MemberKindsOf.All.Single(k => MemberKindsOf.Named(k).English == named));

    /// <summary>What was typed of the name the completion list shows its rows for, while it shows.</summary>
    public string? NarrowedBy => completion.IsVisible ? filtered?.Typed : null;

    /// <summary>The label of the chosen row, while the list shows.</summary>
    public string? Chosen => completion.IsVisible ? completion.Selected?.Item.Label : null;

    /// <summary>The controls showing the completion list's rows on screen, while it shows.</summary>
    public IReadOnlyList<Control> RowControls => completion.IsVisible ? RowViews(shownOnly: true) : [];

    /// <summary>The controls the completion list has made for its rows, shown or not.</summary>
    public IReadOnlyList<Control> RowsLaidOut => RowViews(shownOnly: false);

    private Control[] RowViews(bool shownOnly) =>
        [.. completion.List.GetRealizedContainers().OfType<ListBoxItem>()
            .Where(row => !shownOnly || (row.IsVisible && completion.List.IndexFromContainer(row) < completion.RowsShown))
            .Select(row => row.Presenter?.Child).OfType<Control>()];

    /// <summary>The keys the open list takes before the editor does (Up, Down, Enter, Tab, Escape, its filters' keys while
    /// it shows them), Tab's template after its abbreviation, and a Tab held for the list on its way.</summary>
    public bool TakeKey(string action)
    {
        if (completion.IsVisible && completion.Filters.Toggle(MemberKindsOf.OfAction(action)))
        {
            return true;
        }
        if (open is not null && action is EditorActions.Up or EditorActions.Down or EditorActions.PageUp or EditorActions.PageDown
            or EditorActions.NewLine or EditorActions.Indent)
        {
            // From the rows of the name as typed, whose filter landing later would have chosen its first row again.
            FilterNow();
        }
        if (!completion.IsVisible && (open is not null || asking is not null) && action == EditorActions.Escape)
        {
            // A list showing no row yet, still asked for, its rows being made or more to come, is the person's to dismiss too.
            Close();
        }
        if (completion.IsVisible)
        {
            switch (action)
            {
                case EditorActions.Up:
                    Move(-1);
                    return true;
                case EditorActions.Down:
                    Move(1);
                    return true;
                case EditorActions.PageUp:
                    Move(-9);
                    return true;
                case EditorActions.PageDown:
                    Move(9);
                    return true;
                case EditorActions.NewLine or EditorActions.Indent when completion.Selected is null:
                    // Filtered to no row: the key is the editor's.
                    Close();
                    return false;
                case EditorActions.NewLine or EditorActions.Indent:
                    IdeErrors.Observe(Commit());
                    return true;
                case EditorActions.Escape:
                    Close();
                    return true;
            }
        }
        return action == EditorActions.Indent && !Editor.IsInSnippet && (TryExpandTemplate() || HoldTab());
    }

    private void Move(int step)
    {
        moving = true;
        try
        {
            completion.Move(step);
        }
        finally
        {
            moving = false;
        }
    }

    /// <summary>Tells a screen reader the item chosen: its name, its kind and where it stands, at once as the keys move it,
    /// after what it is saying as the list opens or narrows to another item; never again for rows that keep the item, however
    /// late they come (a list the server is asked again for as the name is typed, its items new).</summary>
    private void TellChosen(bool opening)
    {
        if (completion.Selected is not null)
        {
            hearing.Tell(Said, moving ? Urgency.Assertive : Urgency.Polite);
        }

        Words Said()
        {
            if (completion.Selected is not { } row)
            {
                return Words.Verbatim(string.Empty);
            }
            Words said = PopupPlacement.Chosen(Words.Verbatim(row.Item.Label), KindWords(row.Item), completion.ChosenAt, completion.Rows.Count);
            return opening ? AssistWords.CompletionTold(said) : said;
        }
    }

    /// <summary>Tells a screen reader the chosen item's documentation, the words of the card beside the list, as Quick
    /// Documentation asks while the list is open; once the card comes where it has yet to.</summary>
    public void SayDocumentation()
    {
        if (!completion.IsVisible || completion.Selected is not { } row)
        {
            return;
        }
        if (CardHolds)
        {
            popups.Tell(itemCard.Text, Urgency.Polite, itemCard);
            return;
        }
        documentationAsked = row.Item;
        IdeErrors.Observe(DescribeSelected());
    }

    /// <summary>Whether the card beside the list holds the chosen item's words: shown, or waiting for room beside it.</summary>
    private bool CardHolds => itemCard.IsVisible || popups.WaitsBeside(itemCard);

    /// <summary>The card beside the list came, or none will, for an item: its words told where they were asked for.</summary>
    private void Described(CompletionItem item)
    {
        if (!CompletionItem.Same(documentationAsked, item))
        {
            return;
        }
        documentationAsked = null;
        popups.Tell(CardHolds ? itemCard.Text : AssistWords.NoDocumentationFor(Words.Verbatim(item.Label)), Urgency.Polite, itemCard);
    }

    /// <summary>What a kind of item is called, said after its name.</summary>
    private static Words? KindWords(CompletionItem item) => item.Names switch
    {
        Roslyn.Extension.CompletionKind.Local => AssistWords.CompletionKindLocal,
        Roslyn.Extension.CompletionKind.Parameter => AssistWords.CompletionKindParameter,
        Roslyn.Extension.CompletionKind.NamedArgument => AssistWords.CompletionKindNamedArgument,
        Roslyn.Extension.CompletionKind.ExtensionMethod => AssistWords.CompletionKindExtensionMethod,
        _ => KindWords(item.Kind),
    };

    private static Words? KindWords(CompletionItemKind? kind) => kind switch
    {
        CompletionItemKind.Method or CompletionItemKind.Function => AssistWords.CompletionKindMethod,
        CompletionItemKind.Constructor => AssistWords.CompletionKindConstructor,
        CompletionItemKind.Field => AssistWords.CompletionKindField,
        CompletionItemKind.Variable => AssistWords.CompletionKindVariable,
        CompletionItemKind.Class => AssistWords.CompletionKindClass,
        CompletionItemKind.Interface => AssistWords.CompletionKindInterface,
        CompletionItemKind.Module => AssistWords.CompletionKindNamespace,
        CompletionItemKind.Property => AssistWords.CompletionKindProperty,
        CompletionItemKind.Unit => AssistWords.CompletionKindUnit,
        CompletionItemKind.Value => AssistWords.CompletionKindValue,
        CompletionItemKind.Enum => AssistWords.CompletionKindEnum,
        CompletionItemKind.Keyword => AssistWords.CompletionKindKeyword,
        CompletionItemKind.Snippet => AssistWords.CompletionKindTemplate,
        CompletionItemKind.Color => AssistWords.CompletionKindColour,
        CompletionItemKind.File => AssistWords.CompletionKindFile,
        CompletionItemKind.Reference => AssistWords.CompletionKindReference,
        CompletionItemKind.Folder => AssistWords.CompletionKindFolder,
        CompletionItemKind.EnumMember => AssistWords.CompletionKindEnumMember,
        CompletionItemKind.Constant => AssistWords.CompletionKindConstant,
        CompletionItemKind.Struct => AssistWords.CompletionKindStruct,
        CompletionItemKind.Event => AssistWords.CompletionKindEvent,
        CompletionItemKind.Operator => AssistWords.CompletionKindOperator,
        CompletionItemKind.TypeParameter => AssistWords.CompletionKindTypeParameter,
        _ => null,
    };

    /// <summary>What was just typed narrows the open list, commits its item or closes it; then opens what the language
    /// opens for it. A list is open from the moment a language opens it, its first rows shown or not.</summary>
    public void Typed(string text)
    {
        if (open is not null)
        {
            if (text.All(IsWordChar))
            {
                Filter();
                if (open is { IsIncomplete: true })
                {
                    // The server listed only some of what fits: what is typed now narrows it to the rest.
                    IdeErrors.Observe(Start(null, incomplete: true));
                }
                return;
            }
            if (CommitsOn(text) is { } end)
            {
                IdeErrors.Observe(CommitOn(text, end));
                return;
            }
            Close();
        }
        context.Languages.Typed(text);
    }

    /// <summary>Where the name typed so far ends, when what was just typed is one of the chosen item's commit
    /// characters (the server's: a dot, a bracket, a semicolon), so the item goes in before it; null otherwise. Space
    /// is not one, and nothing commits before a letter of the name is typed.</summary>
    private int? CommitsOn(string text)
    {
        if (open is null || text.Length != 1 || text == " ")
        {
            return null;
        }
        int end = Editor.Selections.Primary.Caret - 1;
        if (end <= open.Start || end > Editor.Document.Snapshot.Length || Editor.Document.Snapshot[end] != text[0])
        {
            return null;
        }
        // The item chosen among the rows of the name as typed before the character, its filter landed or not.
        FilterNow(end);
        if (open is null || !completion.IsVisible || completion.Selected is not { } row || templatesOffered.ContainsKey(row.Item) || postfixOffered.ContainsKey(row.Item))
        {
            return null;
        }
        return (row.Item.CommitCharacters ?? open.CommitCharacters).Contains(text) ? end : null;
    }

    /// <summary>The chosen item goes in before the commit character typed, and the character then does what it does
    /// after any name: a dot lists members, a bracket shows the signature.</summary>
    private async Task CommitOn(string text, int end)
    {
        using (BackgroundWork.Scope())
        {
            await CommitCore(end);
            context.Languages.Typed(text);
        }
    }

    /// <summary>Filters once the move's input is done: a typed character moves the caret before the editor says what was
    /// typed, and a commit character must find the list still open. A list still asked for is let go at once once the
    /// caret has left its name, so its answer never opens it.</summary>
    public void CaretMoved()
    {
        if (open is not null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(Filter);
        }
        else if (asking is { } ask && !StillAsked(ask))
        {
            Close();
        }
    }

    /// <summary>The list for the caret, as the shown file's language makes it.</summary>
    public async Task Start(string? trigger, bool incomplete = false)
    {
        using (BackgroundWork.Scope())
        {
            Ask ask = AskHere();
            try
            {
                await context.Languages.CompleteAsync(trigger, incomplete);
            }
            finally
            {
                AskEnded(ask);
            }
        }
    }

    /// <summary>A list being asked for, from the key that asks until a language opens it or gives it up: the document it is
    /// asked in, where its name starts as far as the caret then tells (as an open list's <see cref="Completion.Start"/>,
    /// where it was asked), and the text's version at the last look, so a caret moved alone is told from one moved by
    /// typing.</summary>
    private sealed class Ask(TextDocument document, int from, bool forWord)
    {
        /// <summary>Whether it is asked for a word begun, which is taken back once the caret is at its start again.</summary>
        public bool ForWord => forWord;

        public TextDocument Document => document;

        public int From => from;

        public int Seen { get; set; } = document.Version;
    }

    /// <summary>The list being asked for, while none is open; what Escape, or the caret moved out of its name, lets go.</summary>
    private Ask? asking;

    /// <summary>A list asked for at the caret, in place of any asked before.</summary>
    private Ask AskHere()
    {
        LetGoOfAsking();
        TextDocument document = Editor.Document;
        TextSnapshot text = document.Snapshot;
        int caret = Math.Min(Editor.Selections.Primary.Caret, text.Length);
        int from = caret;
        while (from > 0 && IsWordChar(text[from - 1]))
        {
            from--;
        }
        Ask ask = new(document, from, from < caret);
        asking = ask;
        Follow(document);
        return ask;
    }

    /// <summary>The document a list is shown or asked for in, heard for an Undo or Redo.</summary>
    private TextDocument? followed;

    /// <summary>Follows the document a list is for until it closes: an Undo or Redo takes back the word it answers, or what
    /// stood round it, so it goes, and an Enter meant for the code finds none.</summary>
    private void Follow(TextDocument? document)
    {
        if (followed == document)
        {
            return;
        }
        followed?.Changed -= TakenBack;
        followed = document;
        followed?.Changed += TakenBack;
    }

    private void TakenBack(object? sender, DocumentChangedEventArgs change)
    {
        if (change.Reason != ChangeReason.Edit)
        {
            TypingLeft();
        }
    }

    private void LetGoOfAsking() => asking = null;

    /// <summary>An ask over, its list open or none to come, unless another was made since.</summary>
    private void AskEnded(Ask ask)
    {
        if (!ReferenceEquals(asking, ask))
        {
            return;
        }
        LetGoOfAsking();
        if (open is null)
        {
            LetGoOfTab(types: true);
        }
    }

    /// <summary>Whether a list is the caret's: one caret, or carets filling a template's variable in each of its places
    /// (<see cref="CodeEditor.FillsLinkedPlaces"/>), the list asked at the primary and its item going in at each alike.</summary>
    private bool OneCaret => !Editor.Selections.HasMultiple || Editor.FillsLinkedPlaces;

    /// <summary>Whether the caret is still where a list is asked for: one caret (or the primary of a template's linked places,
    /// <see cref="OneCaret"/>), in the same document, not before the name's start, and moved with the text typed or, moved
    /// alone, still in the name. What is typed is the list's to narrow by its own characters as it opens
    /// (<see cref="NarrowedTo"/>), as an open list narrows by them.</summary>
    private bool StillAsked(Ask ask)
    {
        int caret = Editor.Selections.Primary.Caret;
        int from = ask.From;
        if (Editor.Document != ask.Document || !OneCaret || caret < from || (ask.ForWord && caret == from))
        {
            return false;
        }
        if (ask.Document.Version != ask.Seen)
        {
            ask.Seen = ask.Document.Version;
            return true;
        }
        TextSnapshot text = ask.Document.Snapshot;
        for (int at = from; at < caret; at++)
        {
            if (!IsWordChar(text[at]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Smart Type Completion: the server's items at the caret whose type fits the one C# expects there, alone, as
    /// Passenger's extension finds them (<see cref="Roslyn.Extension.FittingNames"/>); said why where no type is expected or
    /// nothing fits.</summary>
    public async Task FittingAsync(LspDocument lsp)
    {
        using (BackgroundWork.Scope())
        {
            Ask ask = AskHere();
            CancellationTokenSource cancel = Asking();
            try
            {
                int caret = Editor.Selections.Primary.Caret;
                TextSnapshot asked = Editor.Document.Snapshot;
                Task<(CompletionList? List, int Version)> listing = lsp.CompletionAsync(caret, null, cancel.Token, false);
                Task<Roslyn.Extension.FittingNames> fitting = lsp.ExtensionAsync<Roslyn.Extension.FittingNames>(Roslyn.Extension.Handlers.TypeFits,
                    new Roslyn.Extension.Caret(lsp.PlaceOf(caret)), cancel.Token);
                await Task.WhenAll(listing, fitting);
                (CompletionList? list, _) = await listing;
                Roslyn.Extension.FittingNames fits = await fitting;
                if (cancel.IsCancellationRequested)
                {
                    return;
                }
                HashSet<string> names = new(fits.Names, StringComparer.Ordinal);
                CompletionItem[] fit = [.. (list?.Items ?? []).Where(i => names.Contains(Unbracketed(i.Label)))];
                if (fits.Expected is not { } expected || fit.Length == 0)
                {
                    Close();
                    context.Say(fits.Expected is { } type ? Refusals.NothingFits(Words.Verbatim(type)) : Refusals.NoTypeExpected);
                    return;
                }
                Made(lsp, list, [fit], null, null, asked, caret, incomplete: false, before: null, fitting: true);
            }
            catch (OperationCanceledException)
            {
                // Asked again, or let go: nothing to show.
            }
            catch (LanguageServerFailed failed)
            {
                context.Failed(ActionTitles.SmartTypeCompletion, failed);
            }
            finally
            {
                AskEnded(ask);
            }
        }

        static string Unbracketed(string label) => label.EndsWith('>') && label.IndexOf('<', StringComparison.Ordinal) is > 0 and int open ? label[..open] : label;
    }

    /// <summary>A list asked for anew, any still coming let go: what tells it it has been asked for again since.</summary>
    public CancellationTokenSource Asking()
    {
        completing?.Cancel();
        CancellationTokenSource cancel = new();
        completing = cancel;
        return cancel;
    }

    /// <summary>The list laid out once ahead of its first use, with a row of each kind, as its window opens: its first
    /// layout makes, styles and shapes all its rows' controls, which the window's first list would wait for.</summary>
    public void LayOutAhead()
    {
        if (completion.IsVisible)
        {
            return;
        }
        CompletionItemKind[] kinds = Enum.GetValues<CompletionItemKind>();
        completion.LayOutAhead([.. Enumerable.Range(0, 12).Select(i => Row(new CompletionItem
        {
            Label = new string('m', 4 + i * 3),
            Kind = kinds[i % kinds.Length],
            Said = i % 2 == 0 ? Words.Verbatim(new string('n', 6 + i)) : null,
        }, MemberKinds.None))]);
    }

    /// <summary>A list a language made, shown narrowed to what has been typed.</summary>
    public void Open(Completion list)
    {
        LetGoOfAsking();
        templatesOffered.Clear();
        templatesFor = null;
        postfixOffered.Clear();
        open = list;
        Follow(Editor.Document);
        lastAsked = null;
        Filter();
    }

    /// <summary>What a language lists ahead of its server's items, merged by label: where the name they complete starts,
    /// the items, and the text after the caret they replace (null for the server's items' own).</summary>
    public readonly record struct OwnItems(int Start, IReadOnlyList<CompletionItem> Items, string? Tail)
    {
        /// <summary>The characters beyond a name's that narrow the list rather than close it (a path's '/').</summary>
        public string? WordCharacters { get; init; }

        /// <summary>Whether a server's item is the same as one of these by its name alone, its label's call parentheses
        /// (Godot's <c>get_tree()</c>, <c>emit(…)</c>) taken off.</summary>
        public bool ByName { get; init; }
    }

    /// <summary>A label as its name alone: <c>get_tree()</c>, <c>emit(…)</c> as get_tree, emit.</summary>
    private static string NameOf(string label) => label.EndsWith(')') && label.IndexOf('(', StringComparison.Ordinal) is > 0 and int open ? label[..open] : label;

    /// <summary>The language server's list at the caret: a language's own items first (<paramref name="own"/>), unless
    /// <paramref name="first"/> lists its own alone; then the server's, the live templates that may go here (not in a web
    /// file) and the postfix templates.</summary>
    public async Task ServerListAsync(LspDocument lsp, string? trigger, bool incomplete, WebDocument? web,
        Func<TextSnapshot, int, CancellationToken, Task<OwnItems?>>? own = null, Func<CancellationToken, Task<bool>>? first = null)
    {
        CancellationTokenSource cancel = Asking();
        try
        {
            if (first is not null && await first(cancel.Token))
            {
                return;
            }
            int caret = Editor.Selections.Primary.Caret;
            TextSnapshot asked = Editor.Document.Snapshot;
            // The server asked first, so it works out its list while the language finds its own items.
            Task<(CompletionList? List, int Version)> listing = lsp.CompletionAsync(caret, trigger, cancel.Token, incomplete);
            Task<Roslyn.Extension.ComponentTaken>? taking = lsp.IsRazor && RazorCompletion.IsInTag(asked, caret) && context.CSharp is { } service && context.Editors.Active is { } page
                ? service.ComponentTakesAsync(page.Path, lsp.PlaceOf(caret), cancel.Token) : null;
            Task<OwnItems?> finding = own is null ? Task.FromResult<OwnItems?>(null) : own(asked, caret, cancel.Token);
            TextDocument document = Editor.Document;
            bool waited = !finding.IsCompleted;
            await Task.WhenAll(listing, finding);
            OwnItems? named = await finding;
            // Typed on while the language looked for its own, which then finds none: looked for again in the text as it stands.
            for (TextSnapshot looked = asked; waited && named is null && !cancel.IsCancellationRequested && Editor.Document == document && document.Snapshot != looked;)
            {
                looked = document.Snapshot;
                named = await own!(looked, Editor.Selections.Primary.Caret, cancel.Token);
            }
            (CompletionList? list, _) = await listing;
            IReadOnlyList<CompletionItem> served = await ServedAsync(list?.Items ?? [], named, lsp, cancel.Token);
            served = taking is null ? served : RazorCompletion.Taken(served, await taking);
            served = lsp.IsRazor ? RazorCompletion.Fitted(served, asked, caret) : served;
            if (cancel.IsCancellationRequested)
            {
                return;
            }
            Completion? shown = null;
            if (served.Count > 0 || named is not null)
            {
                shown = Made(lsp, list, [served], named, web, asked, caret, list?.IsIncomplete ?? false, before: null);
            }
            else if (list?.Later is null)
            {
                Close();
                return;
            }
            if (list?.Later is not { } coming)
            {
                return;
            }
            Completion? waiting = open;
            Completion? grown = null;
            try
            {
                // The items of namespaces not imported, which the server lists after all the rest, added as they come.
                CompletionList? rest = await coming;
                IReadOnlyList<CompletionItem> later = await ServedAsync(rest?.Items ?? [], named, lsp, cancel.Token);
                if (!cancel.IsCancellationRequested && ReferenceEquals(open, waiting) && later.Count > 0)
                {
                    grown = Made(lsp, list, [served, later], named, web, asked, caret, list.IsIncomplete || rest!.IsIncomplete, shown);
                }
            }
            finally
            {
                // Nothing more can come: a list with no row goes, as one the server sent none for, or will once its rows land.
                shown?.Coming = false;
                if (grown is null && !cancel.IsCancellationRequested && ReferenceEquals(open, waiting)
                    && (shown is null || (!completion.IsVisible && filtered is { } rowless && ReferenceEquals(rowless.List, shown))))
                {
                    Close();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Typed on: the list is asked for again.
        }
        catch (LanguageServerFailed)
        {
            // No list, as with nothing to offer; typing on asks again.
        }
    }

    /// <summary>The server's items a list offers: those a language's own items leave, and that replace the stretch its name
    /// does; matched off the UI thread, as a language may list thousands of its own (a resource's keys, a Godot project's
    /// files), its server as many.</summary>
    private static async Task<IReadOnlyList<CompletionItem>> ServedAsync(IReadOnlyList<CompletionItem> items, OwnItems? named, LspDocument lsp, CancellationToken cancel)
    {
        if (named is not { } mine || items.Count == 0)
        {
            return items;
        }
        ServerLines lines = ServerLines.Of(lsp.Text.Snapshot);
        return await BackgroundWork.Run(() =>
        {
            HashSet<string> labels = [.. mine.Items.Select(i => i.Label)];
            // A server's item that would replace another stretch than the name's could not go in where the name does.
            return (IReadOnlyList<CompletionItem>)[.. items.Where(i => !labels.Contains(mine.ByName ? NameOf(i.Label) : i.Label)
                && (i.TextEdit is not { } replaced || lines.OffsetOf(replaced.Range.Start) == mine.Start))];
        }, cancel);
    }

    /// <summary>A list opened, or for none the one open closed.</summary>
    public void OpenOrClose(Completion? found)
    {
        if (found is null)
        {
            Close();
        }
        else
        {
            Open(found);
        }
    }

    /// <summary>The list opened of the server's items asked at <paramref name="caret"/>, its parts in order, a language's
    /// own first and the templates last, but for a list of what fits a type (<paramref name="fitting"/>); one grown by items
    /// as they came starts where the one it grew from (<paramref name="before"/>) did.</summary>
    private Completion Made(LspDocument lsp, CompletionList? list, IReadOnlyList<CompletionItem>[] parts, OwnItems? named, WebDocument? web,
        TextSnapshot asked, int caret, bool incomplete, Completion? before, bool fitting = false)
    {
        IReadOnlyList<CompletionItem> served = parts.FirstOrDefault(p => p.Count > 0) ?? parts[0];
        int start = named?.Start ?? (served.FirstOrDefault(i => i.TextEdit is not null)?.TextEdit is { } edit
            ? lsp.OffsetOf(edit.Range.Start)
            : lsp.IsRazor ? RazorWordStart(caret, served) : web is not null ? WebAssist.WebWordStart(web, Editor.Document.Snapshot, caret) : context.WordStart(caret));
        // A template goes in for the name as typed by now: where the list was asked at is the middle of a name typed on, where none goes.
        int typed = Editor.Selections.Primary.Caret;
        // The live templates that may go here are listed with the server's items, ahead of a keyword they share.
        TemplateScope scope = web is null && context.Syntax is { } syntax ? TemplateScopes.At(syntax, typed).Scope : TemplateScope.None;
        if (templatesFor != (Templates, scope))
        {
            templatesOffered.Clear();
            foreach (LiveTemplate template in Templates.In(scope))
            {
                templatesOffered[new CompletionItem { Label = template.Abbreviation, Kind = CompletionItemKind.Snippet, Said = template.Described, SortText = "!" + template.Abbreviation }] = template;
            }
            templatesFor = (Templates, scope);
        }
        if (before is null)
        {
            postfixOffered.Clear();
            foreach ((PostfixTemplate postfix, PostfixTarget target) in Templates.PostfixInCompletion ? Postfixes(Math.Min(start, typed), typed) : [])
            {
                postfixOffered[new CompletionItem { Label = postfix.Name, Kind = CompletionItemKind.Snippet, Said = Words.Code(postfix.Example), SortText = "~" + postfix.Name }] = (postfix, target);
            }
        }
        IReadOnlyList<CompletionItem> ahead = named?.Items ?? [];
        // A template goes in at one caret, so none is offered where the carets fill a template's linked places.
        CompletionItem[] offered = fitting || Editor.Selections.HasMultiple ? [] : [.. templatesOffered.Keys, .. postfixOffered.Keys];
        int listStart = before?.Start ?? Math.Min(start, typed);
        string listTail = named is { Tail: { } tail } ? tail : web is not null ? Tail(asked, served, caret) : string.Empty;
        string lead = web is not null && start < caret && caret <= asked.Length ? asked.GetText(start, caret - start) : string.Empty;
        LetGoOfAsking();
        open = new Completion(new Joined([ahead, .. parts, offered]), listStart, list?.ItemDefaults?.CommitCharacters ?? [], incomplete)
        {
            Tail = listTail,
            WordCharacters = named?.WordCharacters ?? string.Empty,
            Lead = lead,
            Coming = !fitting && before is null && list?.Later is not null,
        };
        Follow(Editor.Document);
        Filter();
        return open;
    }

    /// <summary>A list's parts read as one list in their order, so a list of every type in reach is made without a copy.</summary>
    private sealed class Joined(IReadOnlyList<CompletionItem>[] parts) : IReadOnlyList<CompletionItem>
    {
        public int Count { get; } = parts.Sum(p => p.Count);

        public CompletionItem this[int index]
        {
            get
            {
                foreach (IReadOnlyList<CompletionItem> part in parts)
                {
                    if (index < part.Count)
                    {
                        return part[index];
                    }
                    index -= part.Count;
                }
                throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        public IEnumerator<CompletionItem> GetEnumerator() => parts.SelectMany(p => p).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>What a list is narrowed by: the text typed since it opened, what of it an item with no filter text of its
    /// own is matched by, how alike two scores must be to keep the list's own order, the list's ranking, and the kinds of
    /// member its filters keep (none for every item).</summary>
    private readonly record struct Narrowing(Completion List, string Typed, string Bare, int Alike, RankedList Ranked, MemberKinds Kinds);

    /// <summary>How many filters were asked for, the last the only one shown when it lands; what the last asked was for,
    /// so the same name asked again (a key's caret move after its text) is not filtered twice; and what the rows shown were
    /// filtered by.</summary>
    private int filters;
    private (Completion List, string Typed, MemberKinds Kinds, int Filter)? lastAsked;
    private (Completion List, string Typed, MemberKinds Kinds)? filtered;

    /// <summary>The open list's ranking, made for it once.</summary>
    private RankedList? ranked;

    /// <summary>The next rows held by a test (<see cref="HoldNextRows"/>): what they wait for, and done once they wait.</summary>
    private (Task Until, TaskCompletionSource Holding)? rowsHeld;

    /// <summary>Holds the next rows the list is narrowed to, made and not yet shown, until <paramref name="until"/> ends,
    /// for a test of what typing on does meanwhile. Done once they are held.</summary>
    public Task HoldNextRows(Task until)
    {
        TaskCompletionSource holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        rowsHeld = (until, holding);
        return holding.Task;
    }

    /// <summary>Whether the list shown was opened for a word begun: once Backspace has taken it all back the list answers
    /// nothing, and an Enter meant for the code finds none. One opened at a dot, or asked for with nothing typed, stays.</summary>
    private bool forWord;

    /// <summary>What the open list is narrowed by with the name typed up to <paramref name="end"/> (the caret when not
    /// given); null, the list closed, once the caret has left the name or what is typed is no name.</summary>
    private Narrowing? NarrowedTo(int? end = null)
    {
        if (open is null)
        {
            return null;
        }
        TextSnapshot text = Editor.Document.Snapshot;
        int caret = end ?? Editor.Selections.Primary.Caret;
        if (caret < open.Start || !OneCaret || (Editor.Selections.HasMultiple && open.Own is not null))
        {
            Close();
            return null;
        }
        string typed = text.GetText(open.Start, caret - open.Start);
        // A web server's items may replace what came before the name (TypeScript's the member's dot), there as it asked.
        string lead = open.Lead;
        int skip = 0;
        while (skip < lead.Length && !IsWordChar(lead[skip]))
        {
            skip++;
        }
        bool led = skip > 0 && typed.StartsWith(lead[..skip], StringComparison.Ordinal) && typed[skip..].All(IsWordChar);
        if (!led && !typed.All(IsWordChar))
        {
            Close();
            return null;
        }
        if (forWord && completion.IsVisible && (led ? typed.Length == skip : typed.Length == 0))
        {
            Close();
            return null;
        }
        if (!ReferenceEquals(ranked?.List, open))
        {
            ranked = new RankedList(open);
        }
        return new Narrowing(open, typed, led ? typed[skip..] : typed, open.Alike, ranked, completion.Filters.On);
    }

    /// <summary>The list narrowed to what has been typed since it opened: prefix matches first (an exact-case one first of
    /// those), then CamelHumps, then anywhere in the name. Scored and made into rows on the thread pool, since a
    /// statement's list is every type in reach, and shown as it lands unless a later key's filter was asked for since.</summary>
    private void Filter()
    {
        if (NarrowedTo() is not { } narrowing || lastAsked == (narrowing.List, narrowing.Typed, narrowing.Kinds, filters))
        {
            return;
        }
        lastAsked = (narrowing.List, narrowing.Typed, narrowing.Kinds, ++filters);
        IdeErrors.Observe(FilterAsync(narrowing, filters));
    }

    private async Task FilterAsync(Narrowing narrowing, int asked)
    {
        CompletionRow[] rows = await BackgroundWork.Run(() => Rows(narrowing));
        if (rowsHeld is { } held)
        {
            rowsHeld = null;
            held.Holding.SetResult();
            await held.Until;
        }
        if (asked == filters && open == narrowing.List)
        {
            ShowRows(narrowing, rows);
        }
    }

    /// <summary>The list shown for the name as typed up to <paramref name="end"/>, filtered here should its filter not have
    /// landed yet: what commits or moves the choice must find the rows of the name as typed.</summary>
    private void FilterNow(int? end = null)
    {
        if (NarrowedTo(end) is not { } narrowing || filtered == (narrowing.List, narrowing.Typed, narrowing.Kinds))
        {
            return;
        }
        lastAsked = (narrowing.List, narrowing.Typed, narrowing.Kinds, ++filters);
        ShowRows(narrowing, Rows(narrowing));
    }

    private void ShowRows(Narrowing narrowing, CompletionRow[] rows)
    {
        if (rows.Length == 0)
        {
            if (narrowing.List.Coming)
            {
                completion.Show([]);
                completion.IsVisible = false;
                popups.HideBeside(itemCard);
                filtered = (narrowing.List, narrowing.Typed, narrowing.Kinds);
                return;
            }
            if (narrowing.Kinds == MemberKinds.None || !completion.IsVisible)
            {
                Close();
                return;
            }
            // Filtered to no row: the filters stay to be turned off.
        }
        bool opening = !completion.IsVisible;
        // A list the person's Enter would commit from, which an agent's action never opens.
        if (opening && AgentAsks.Refused())
        {
            Close();
            return;
        }
        // The rows of the name as shown, the list grown, answered again or filtered, keep the item chosen and the place scrolled to.
        bool sameList = filtered is { } shown && ReferenceEquals(shown.List, narrowing.List);
        bool sameName = !opening && filtered is { } before && before.Typed == narrowing.Typed && before.List.Start == narrowing.List.Start;
        completion.Show(rows, sameName);
        if (sameName)
        {
            hearing.Changed();
        }
        else
        {
            hearing.Typed();
        }
        if (opening)
        {
            forWord = narrowing.Bare.Length > 0;
        }
        if (opening || !sameList)
        {
            completion.Filters.Offer(AfterDot(narrowing.List) || narrowing.List.KindOf is not null ? narrowing.Ranked.Kinds : MemberKinds.None, fresh: opening);
        }
        filtered = (narrowing.List, narrowing.Typed, narrowing.Kinds);
        bool opens = !completion.IsVisible;
        completion.IsVisible = true;
        if (opens)
        {
            Opened?.Invoke(this, EventArgs.Empty);
        }
        if (TakesHeldTab())
        {
            return;
        }
        PlaceAt(narrowing.List.Start);
        if (opening)
        {
            TellChosen(opening: true);
            // Its first item's card, which the choice made before the list showed came too early to show.
            IdeErrors.Observe(DescribeSelected());
        }
    }

    /// <summary>The rows a list shows narrowed (<see cref="RankedList.Rows"/>); reads nothing of the window's, so it runs
    /// off the UI thread.</summary>
    private static CompletionRow[] Rows(Narrowing narrowing) => narrowing.Ranked.Rows(narrowing.Typed, narrowing.Bare, narrowing.Alike, narrowing.Kinds);

    /// <summary>Whether a list completes a member after its dot, where its filters by kind are offered.</summary>
    private bool AfterDot(Completion list) =>
        list.Own is null && Editor.Document.Snapshot is var text && list.Start > 0 && list.Start <= text.Length && text[list.Start - 1] == '.';

    /// <summary>The most rows the list shows.</summary>
    private const int MostShown = 200;

    /// <summary>A list's ranking (<see cref="CompletionRanking"/>) and a place for the row each item makes, both made from its
    /// items the first time it is narrowed, off the UI thread since a statement's list is every type in reach (made as a
    /// list's later part joins it too); each row made once it is first shown.
    /// Its items that match what was typed are the best first, the higher score over the list's
    /// <see cref="Completion.Alike"/>, then the one the server preselects, then by its sort text; where the server says
    /// how well its items fit the place (C#'s), the one that fits better first among those matched the same way. Only the
    /// best <see cref="MostShown"/> kept. An item with no filter text of its own is matched by what was typed less a web
    /// server's lead.</summary>
    private sealed class RankedList(Completion list)
    {
        private readonly Lazy<(CompletionRanking Ranking, CompletionRow?[] Rows)> ranked = new(() => (new CompletionRanking([.. list.Items.Select(item => Ranked(list, item))]),
            new CompletionRow?[list.Items.Count]));

        /// <summary>An item as it is ranked: one of object's own members, which every value has, by its name alone, as the server
        /// puts GetHashCode first for its type wherever a number is wanted.</summary>
        private static CompletionRanking.Entry Ranked(Completion list, CompletionItem item)
        {
            bool everyones = item is { Kind: CompletionItemKind.Method, Label: nameof(Equals) or nameof(GetHashCode) or nameof(GetType) or nameof(ToString) };
            return new CompletionRanking.Entry(Matched(list, item.FilterText ?? item.Label), item.FilterText is not null, item.Preselect == true && !everyones,
                item.SortText ?? item.Label, everyones ? 0 : item.MatchPriority)
            {
                Behind = everyones ? 1 : item is { Kind: CompletionItemKind.Snippet, SortText: ['~', ..] } ? 2 : 0,
                NeedsUsing = item.NeedsUsing,
                ByWords = item.ByWords,
            };
        }

        /// <summary>The text an item or what was typed is matched by: folded, case and accents passed over, in a list of words
        /// (<see cref="Completion.OfWords"/>), else as it is written.</summary>
        private static string Matched(Completion list, string text) => list.OfWords ? WordsMatch.Folded(text) : text;

        /// <summary>The kind of member each item names, and every kind among them.</summary>
        private readonly Lazy<(MemberKinds[] Each, MemberKinds All)> kinds = new(() =>
        {
            MemberKinds[] each = [.. list.Items.Select(item => list.KindOf?.Invoke(item) ?? MemberKindsOf.Of(item))];
            return (each, each.Aggregate(MemberKinds.None, (all, kind) => all | kind));
        });

        public Completion List => list;

        /// <summary>Every kind of member the list's items name.</summary>
        public MemberKinds Kinds => kinds.Value.All;

        public CompletionRow[] Rows(string typed, string bare, int alike, MemberKinds kept)
        {
            (CompletionRanking ranking, CompletionRow?[] rows) = ranked.Value;
            MemberKinds[] each = kinds.Value.Each;
            int[] shown = ranking.Shown(Matched(list, typed), Matched(list, bare), alike, MostShown, kept == MemberKinds.None ? null : i => (each[i] & kept) != 0);
            CompletionRow[] made = new CompletionRow[shown.Length];
            for (int i = 0; i < shown.Length; i++)
            {
                int at = shown[i];
                made[i] = Volatile.Read(ref rows[at]) ?? Interlocked.CompareExchange(ref rows[at], Row(list.Items[at], kinds.Value.Each[at]), null) ?? rows[at]!;
            }
            return made;
        }
    }

    private async Task Commit()
    {
        using (BackgroundWork.Scope())
        {
            await CommitCore();
        }
    }

    /// <summary>Whether a C# method chosen by Enter, Tab or a click is written called where the code calls it, as Settings
    /// leaves it.</summary>
    public bool CallsMethods { get; set; } = true;

    /// <summary>The chosen item in place of the name typed, up to <paramref name="end"/> (the caret when not given).</summary>
    private async Task CommitCore(int? end = null)
    {
        FilterNow(end);
        if (open is null || !completion.IsVisible || completion.Selected is not { } row)
        {
            return;
        }
        if (open.Own is { } language)
        {
            int from = open.Start;
            Close(committed: true);
            language.Commit(row.Item, from);
            return;
        }
        LspDocument? lsp = context.Current?.Lsp;
        if (lsp is null && !open.Settings)
        {
            return;
        }
        int start = open.Start;
        string tail = open.Tail;
        Close(committed: true);
        CompletionItem item = row.Item;
        if (templatesOffered.TryGetValue(item, out LiveTemplate? chosen))
        {
            Expand(chosen, start, Editor.Selections.Primary.Caret);
            return;
        }
        if (postfixOffered.TryGetValue(item, out (PostfixTemplate Template, PostfixTarget Target) postfix))
        {
            ExpandPostfix(postfix.Template, postfix.Target, Editor.Selections.Primary.Caret);
            return;
        }
        TextDocument document = Editor.Document;
        IndentOptions indent = Editor.Indent;
        using ChangeTracker asked = new(document);
        int typed = end ?? Editor.Selections.Primary.Caret;
        try
        {
            if (item.Data is not null && item.AdditionalTextEdits is null && lsp is not null)
            {
                item = await lsp.ResolveAsync(item) ?? item;
            }
        }
        catch (LanguageServerFailed)
        {
            // The item goes in as listed, without what resolving would have added (a using it needs).
        }
        // The editor shows another file now: the item was for the one it showed.
        if (Editor.Document != document)
        {
            return;
        }
        if (ClientCommands.CompletionEdit(item) is { } complex)
        {
            CommitWhole(asked, complex, start, typed, indent);
            return;
        }
        start = asked.MapOffset(start);
        int caret = Math.Min(asked.MapOffset(typed), Editor.Document.Snapshot.Length);
        int named = caret;
        // What the item replaces after the caret, still there (a JSON string's closing quote): it goes with the name typed.
        if (tail.Length > 0 && caret + tail.Length <= Editor.Document.Snapshot.Length && Editor.Document.Snapshot.GetText(caret, tail.Length) == tail)
        {
            caret += tail.Length;
        }
        string insert = item.TextEdit?.NewText ?? item.TextEditText ?? item.InsertText ?? item.Label;
        // Roslyn shows a named argument with its colon but can send only the name as its edit.
        string shown = row.Label;
        if (end is null && lsp?.LanguageId == LanguageIds.CSharp && item.Kind == CompletionItemKind.Variable
            && shown.EndsWith(':') && shown.AsSpan(0, shown.Length - 1).SequenceEqual(insert))
        {
            insert = shown;
            if (caret < document.Snapshot.Length && document.Snapshot[caret] == ':')
            {
                caret++;
            }
        }
        // Reuse a separator already at the caret so accepting a declaration keyword does not double the space.
        if (end is null && lsp?.LanguageId == LanguageIds.CSharp && item.Kind == CompletionItemKind.Keyword
            && item.InsertTextFormat != InsertTextFormat.Snippet && DeclarationKeyword(insert))
        {
            if (caret < document.Snapshot.Length && document.Snapshot[caret] is ' ' or '\t')
            {
                insert += document.Snapshot[caret++];
            }
            else
            {
                insert += " ";
            }
        }
        TextRange final = new(insert.Length, 0);
        // A template's variable filled in several places takes the item in each, its other places as far from their carets.
        int[] linked = Editor.FillsLinkedPlaces
            ? [.. Editor.Selections.Items.Where((_, i) => i != Editor.Selections.PrimaryIndex).Select(s => s.Caret - Editor.Selections.Primary.Caret)]
            : [];
        if (item.InsertTextFormat == InsertTextFormat.Snippet)
        {
            // A snippet (Razor's attribute="$0", a component with its required parameters): its places are Tab's to visit.
            Snippet snippet = Snippet.FromProtocol(insert);
            if (item.AdditionalTextEdits is not { Count: > 0 } && linked.Length == 0)
            {
                Editor.InsertSnippet(TextRange.FromBounds(start, Math.Max(start, caret)), snippet);
                if (item.Reopens)
                {
                    IdeErrors.Observe(Start(null));
                }
                return;
            }
            insert = snippet.Text;
            final = snippet.End;
        }
        int replaced = Math.Max(start, caret);
        List<TextEdit> edits = [new TextEdit(start, replaced - start, insert)];
        // Each linked place's name, typed as the primary's was, as far from its caret.
        TextRange[] copies = [.. linked.Select(away => TextRange.FromBounds(start + away, named + away))];
        edits.AddRange(copies.Select(copy => new TextEdit(copy.Start, copy.Length, insert)));
        if (item.AdditionalTextEdits is { Count: > 0 } extra && WorkspaceEdits.Carried(asked, extra, indent) is { } placed)
        {
            edits.AddRange(placed.Where(e => (e.End <= start || e.Start >= caret) && copies.All(copy => e.End <= copy.Start || e.Start >= copy.End)));
        }
        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        string eol = document.LineEnding;
        List<TextEdit> fitted = Indentation.Fit(document.Snapshot, LineEndings.Fit(document.Snapshot, edits, eol), indent);
        Selection Landing(int from, int to)
        {
            int after = ItemEnd(fitted, from, to);
            return new Selection(after - LineEndings.In(insert[final.Start..], eol).Length, after - LineEndings.In(insert[final.End..], eol).Length);
        }
        Selection landing = Landing(start, replaced);
        int at = Editor.Selections.Primary.Caret;
        // Said, since an item put in with nothing typed is an insertion at the caret, which stays before it; a commit character's caret is past it.
        bool lands = at >= start && at <= replaced;
        long place = document.UndoPlace;
        Selection[] landings = [.. new[] { landing }.Concat(copies.Select(copy => Landing(copy.Start, copy.End))).OrderBy(s => s.Start)];
        Editor.ApplyEdits(fitted, lands ? SelectionSet.Create(landings, Array.IndexOf(landings, landing)) : null);
        if (item.Command is { } command)
        {
            context.Say(CodeActions.NotRun(Words.Verbatim(item.Label), command));
        }
        // Chosen by Enter, Tab or a click: a commit character typed is what follows the name.
        if (CallsMethods && end is null && lands && item.Kind == CompletionItemKind.Method && item.InsertTextFormat != InsertTextFormat.Snippet
            && lsp is { IsCSharp: true } && context.Current is CSharpDocument)
        {
            await CallAsync(lsp, document, place, landing.Caret);
        }
    }

    /// <summary>The method just written, its name ending at <paramref name="named"/>, made a call where the code calls it:
    /// its parentheses after it, the caret between them where an overload takes arguments and its signature shown, else
    /// after them, a '(' or ')' typed straight after taken as typed already. They come as the server answers, in the step
    /// of Undo that wrote the name (from <paramref name="place"/>), and only while the text and the caret stand as the name
    /// left them.</summary>
    private async Task CallAsync(LspDocument lsp, TextDocument document, long place, int named)
    {
        int version = document.Version;
        Roslyn.Extension.CallFound call;
        try
        {
            call = await lsp.CompletionCallAsync(named);
        }
        catch (LanguageServerFailed)
        {
            // The method stays a name alone, as the server listed it.
            return;
        }
        if (!call.Call || Editor.Document != document || document.Version != version || Editor.Selections.HasMultiple
            || Editor.Selections.Primary is not { IsEmpty: true, Caret: var caret } || caret != named)
        {
            return;
        }
        Editor.ApplyEdits([new TextEdit(named, 0, "()")], SelectionSet.Single(named + (call.Arguments ? 1 : 2)));
        document.JoinUndoSince(place);
        // A hand used to typing the call's bracket types it again; the ')' ahead of a caret between them it types over.
        Editor.TakeTypedAgain(call.Arguments ? "(" : "()");
        if (call.Arguments)
        {
            // The call's bracket, as if typed: its signature shows.
            context.Languages.Typed("(");
        }
    }

    /// <summary>A keyword a word always follows: new is left out, as new() and new[] follow it with none.</summary>
    private static bool DeclarationKeyword(string text) => text is
        "public" or "private" or "protected" or "internal" or "static" or "abstract" or "sealed"
        or "virtual" or "override" or "readonly" or "volatile" or "const" or "extern"
        or "unsafe" or "async" or "partial" or "required" or "file" or "ref" or "scoped"
        or "class" or "struct" or "interface" or "enum" or "record" or "delegate" or "event" or "namespace";

    /// <summary>Where the item put in place of <paramref name="start"/> to <paramref name="end"/> ends once the fitted
    /// edits are made: the end of the edit holding it (fitting may widen it or join an edit touching it), moved on by the
    /// edits before it (a using added above), or the item's own end when it changed nothing.</summary>
    private static int ItemEnd(IReadOnlyList<TextEdit> fitted, int start, int end)
    {
        int shift = 0;
        foreach (TextEdit edit in fitted)
        {
            if (edit.Start <= start && edit.End >= end)
            {
                return edit.Start + shift + edit.Text.Length;
            }
            if (edit.Start >= end)
            {
                break;
            }
            shift += edit.Text.Length - edit.Length;
        }
        return end + shift;
    }

    /// <summary>A completion whose code the server writes whole (an override's body, the async an await needs in its
    /// method): its edit in place of the name typed from <paramref name="start"/> to <paramref name="typed"/>, answered for
    /// the text <paramref name="asked"/> began with, and the caret where the server puts it.</summary>
    private void CommitWhole(ChangeTracker asked, ComplexEdit complex, int start, int typed, IndentOptions indent)
    {
        ServerLines lines = ServerLines.Of(asked.Snapshot);
        int from = lines.OffsetOf(complex.Edit.Range.Start);
        int to = lines.OffsetOf(complex.Edit.Range.End);
        string written = complex.Edit.NewText;
        string eol = asked.Document.LineEnding;
        // Roslyn's edit covers the name as it stood when resolved; one that meets the name takes all of what was typed.
        (int first, int last) = from <= typed && to >= start ? (Math.Min(from, start), Math.Max(to, typed)) : (from, to);
        if (LineEndings.Fit(asked.Snapshot, [new TextEdit(first, last - first, written)], eol) is not [TextEdit broken])
        {
            return;
        }
        // The server's caret is an offset in the text its edit leaves, which starts as this edit's does, or after a '\r' it took in.
        int into = complex.Caret is { } caret && caret - from >= 0 && caret - from <= written.Length
            ? Math.Min(LineEndings.In(asked.Snapshot.GetText(broken.Start, first - broken.Start) + written[..(caret - from)], eol).Length, broken.Text.Length)
            : broken.Text.Length;
        if (Indentation.Fit(asked.Snapshot, broken, indent, ref into) is not { } made)
        {
            return;
        }
        if (asked.Map([made]) is not [TextEdit placed])
        {
            context.Say(AssistWords.CompletionNotInserted);
            return;
        }
        Editor.ApplyEdits([placed], SelectionSet.Single(placed.Start + into));
    }

    public void Close() => Close(committed: false);

    /// <summary>Whether something is the list's own or its card's, which may take the keys and leave the list open.</summary>
    public bool Holds(object? element) => element is Visual inside && (completion.IsVisualAncestorOf(inside) || inside == completion || itemCard.IsVisualAncestorOf(inside) || inside == itemCard);

    /// <summary>Nothing more is typed into a list shown or still asked for, which is let go: the keys left the editor, an Undo
    /// or Redo took back its word, or Vim mode left insert mode.</summary>
    public void TypingLeft()
    {
        if (open is not null || asking is not null || completion.IsVisible)
        {
            Close();
        }
    }

    /// <summary>The list closed, said to a screen reader where it showed unless an item chosen from it closed it, its
    /// filters let go of, so the next list is narrowed by none until the person turns one on.</summary>
    private void Close(bool committed)
    {
        bool shown = completion.IsVisible;
        LetGoOfAsking();
        completing?.Cancel();
        describing?.Cancel();
        documentationAsked = null;
        open = null;
        Follow(null);
        lastAsked = null;
        completion.Filters.Offer(MemberKinds.None, fresh: true);
        completion.IsVisible = false;
        popups.HideBeside(itemCard);
        if (shown && !committed)
        {
            popups.Tell(AssistWords.CompletionClosed, Urgency.Polite, completion);
        }
        Closed?.Invoke(this, EventArgs.Empty);
        LetGoOfTab(types: true);
    }

    /// <summary>The documentation beside the completion list: the chosen item's signature and summary, resolved once
    /// the choice rests a moment.</summary>
    private async Task DescribeSelected()
    {
        describing?.Cancel();
        popups.HideBeside(itemCard);
        if (completion.IsVisible && completion.Selected is { } chosen && open?.Own is { } language)
        {
            itemCard.Clear();
            if (language.Describe(chosen.Item, itemCard) && !itemCard.IsEmpty)
            {
                popups.PlaceBeside(itemCard, completion);
            }
            Described(chosen.Item);
            return;
        }
        if (!completion.IsVisible || completion.Selected is not { } row)
        {
            return;
        }
        // None for a file no server reads (a settings file with no JSON server running): its items describe themselves.
        LspDocument? lsp = context.Current?.Lsp;
        CancellationTokenSource cancel = new();
        describing = cancel;
        try
        {
            using (BackgroundWork.Scope())
            {
                await Task.Delay(TimeSpan.FromMilliseconds(120), cancel.Token);
            }
            CompletionItem item = row.Item;
            if (item.Data is not null && item.Documentation is null && lsp is not null && context.Editors.Active is { } shown)
            {
                await context.AnsweredAsync(shown, lsp, (served, asking) => served.ResolveAsync(item, asking), resolved => Describe(row, resolved ?? item, cancel), cancel.Token);
            }
            else
            {
                Describe(row, item, cancel);
            }
        }
        catch (OperationCanceledException)
        {
            // Another item chosen, or the list closed.
        }
        catch (LanguageServerFailed)
        {
            // No card beside the list.
            Described(row.Item);
        }
    }

    /// <summary>The card beside the list for the row still chosen, from its item as the server resolved it.</summary>
    private void Describe(CompletionRow row, CompletionItem item, CancellationTokenSource cancel)
    {
        if (cancel.IsCancellationRequested || !completion.IsVisible || !CompletionItem.Same(completion.Selected?.Item, row.Item))
        {
            return;
        }
        itemCard.Clear();
        Languages.Language? shownIn = context.Editors.Active is { } active && active.Text == Editor.Document ? active.Language : null;
        bool overloads = item.Overloads is { Count: > 1 };
        if (overloads)
        {
            // Every overload the item names, those the call its name already makes no longer fits set back.
            itemCard.AddOverloads(item.Overloads!, item.OverloadFits, shownIn);
        }
        else if ((item.Said?.Shown ?? item.Detail) is { Length: > 0 } detail)
        {
            itemCard.AddServed(detail, null, shownIn);
        }
        if (item.Documentation is { } documented && Shapes.Text(documented) is { Length: > 0 } documentation)
        {
            itemCard.AddDocumentation(documentation, HoverMarkdown.IsPlain(documented, bareIsPlain: true), shownIn == Languages.Language.CSharp, item.Code, overloads);
        }
        if (!itemCard.IsEmpty)
        {
            popups.PlaceBeside(itemCard, completion);
        }
        Described(row.Item);
    }

    /// <summary>A character of the word a completion list narrows by: a C# name's, a web language's name's in its file
    /// (<see cref="WebAssist.IsWebNameChar"/>), and in a Razor file a markup name's too (<c>@onclick</c>,
    /// <c>data-enhance-nav</c>, <c>@bind:after</c>).</summary>
    private bool IsWordChar(char c) => (context.WebCurrent is { } web ? WebAssist.IsWebNameChar(web, c) : AssistContext.IsIdentifierChar(c))
        || (c is '@' or '-' or ':' && context.InRazor) || (open?.WordCharacters.Contains(c) == true);

    /// <summary>Where a Razor list's word starts when its items say no range: back over an identifier, then over as much of
    /// a markup name before it as some item begins with, so <c>data-en</c> is replaced whole by <c>data-enhance-nav</c>
    /// while C#'s <c>a-b</c> completes only <c>b</c>.</summary>
    private int RazorWordStart(int caret, IReadOnlyList<CompletionItem> items)
    {
        TextSnapshot text = Editor.Document.Snapshot;
        int identifier = context.WordStart(caret);
        int start = identifier;
        while (start > 0 && IsWordChar(text[start - 1]))
        {
            start--;
        }
        for (; start < identifier; start++)
        {
            string typed = text.GetText(start, caret - start);
            if (items.Any(i => (i.FilterText ?? i.Label).StartsWith(typed, StringComparison.OrdinalIgnoreCase)))
            {
                return start;
            }
        }
        return identifier;
    }

    /// <summary>A row's badge, the letter and colour of each kind of completion (a local, a parameter, a named argument and
    /// an extension method each its own where the server says which), and the detail at its end: what the server says
    /// beside the label (an item's namespace), else the type its value has or its method returns.</summary>
    private static CompletionRow Row(CompletionItem item, MemberKinds kind)
    {
        (string letter, string brush) = KindBadges.Of(kind == MemberKinds.AttachedProperties ? BadgeKind.AttachedProperty : item.Names switch
        {
            Roslyn.Extension.CompletionKind.Local => BadgeKind.Local,
            Roslyn.Extension.CompletionKind.Parameter => BadgeKind.Parameter,
            Roslyn.Extension.CompletionKind.NamedArgument => BadgeKind.NamedArgument,
            Roslyn.Extension.CompletionKind.ExtensionMethod => BadgeKind.ExtensionMethod,
            _ => KindBadges.Of(item.Kind),
        });
        string detail = item.LabelDetails?.Description ?? item.TypeShown ?? item.Detail ?? string.Empty;
        return new CompletionRow(item, letter, brush, detail);
    }

    /// <summary>An open completion list: its items, where the name it completes starts, the characters that commit an
    /// item that names none of its own, and whether the server left items out until more is typed.</summary>
    public sealed record Completion(IReadOnlyList<CompletionItem> Items, int Start, IReadOnlyList<string> CommitCharacters, bool IsIncomplete)
    {
        /// <summary>Whether its items are words a person reads (a feature's steps and keywords), matched ignoring case and
        /// accents (<see cref="WordsMatch"/>), where a list of names is matched as they are written.</summary>
        public bool OfWords { get; init; }

        /// <summary>A settings file's keys alone, Passenger's own, offered where its JSON server does not run.</summary>
        public bool Settings { get; init; }

        /// <summary>The language whose own items these are (XAML's, an MSBuild file's), which commits, describes and badges
        /// them; null for a server's list.</summary>
        public LanguageAssist? Own { get; init; }

        /// <summary>The kind of member each of a language's own items names, where its list is narrowed by kind as a member
        /// list after its dot is (XAML's attributes: properties, attached properties, events); null to read it from the item.</summary>
        public Func<CompletionItem, MemberKinds>? KindOf { get; init; }

        /// <summary>The characters beyond a name's that narrow the list rather than close it.</summary>
        public string WordCharacters { get; init; } = string.Empty;

        /// <summary>How alike two scores must be to keep the list's own order among them (an MSBuild list's common
        /// properties first), not the shortest name's.</summary>
        public int Alike { get; init; } = 1;

        /// <summary>Whether items are still to be added to the list as they come (C#'s types of namespaces not imported
        /// added to what is in scope): showing no row meanwhile, it stays open for them.</summary>
        public bool Coming { get; set; }

        /// <summary>The text after the caret a web server's items replace as well (a JSON string's closing quote, the rest
        /// of a CSS name the caret is inside), as it stood when the list was asked for; empty for none.</summary>
        public string Tail { get; init; } = string.Empty;

        /// <summary>The text before the caret a web server's items replace, from <see cref="Start"/>, as it stood when the
        /// list was asked for (TypeScript's member dot, a JSON string's opening quote); empty for none.</summary>
        public string Lead { get; init; } = string.Empty;
    }

    /// <summary>The text after the caret a list's items replace, by the first item's range past the caret.</summary>
    private static string Tail(TextSnapshot asked, IReadOnlyList<CompletionItem> items, int caret)
    {
        if (items.FirstOrDefault(i => i.TextEdit is not null)?.TextEdit is not { } edit)
        {
            return string.Empty;
        }
        int end = Math.Min(ServerLines.Of(asked).OffsetOf(edit.Range.End), asked.Length);
        return end > caret && caret <= asked.Length ? asked.GetText(caret, end - caret) : string.Empty;
    }
}
