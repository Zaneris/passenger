using Passenger.App.Web;
using Passenger.App.WebForms;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.App.CSharp;

/// <summary>A Web Forms page's directives and server controls, by Passenger's own reading of it (<see cref="PageChecks"/>): completion
/// lists them ahead of HTML's own, in one list, and the hover card tells a control's, a property's or an event's declaration.
/// Anywhere else in a page it passes to HTML's server.</summary>
internal sealed class PageAssist(AssistContext context, CodeCompletion completion) : LanguageAssist
{
    /// <summary>The session's reading of the open pages.</summary>
    public Func<PageChecks?>? Checks { get; set; }

    /// <summary>Where HTML's server answers for the page, its triggers and names open the list; where it doesn't, or for a handler, a
    /// directive's and a tag's own do.</summary>
    public override bool Typed(string text)
    {
        if (context.Editors.Active is not { } shown || !PageChecks.IsPage(shown) || context.WebCurrent is { Serving: true })
        {
            return false;
        }
        TextSnapshot page = shown.Text.Snapshot;
        int caret = context.Caret;
        if (IsInTag(page, caret))
        {
            OpenOnName(context, completion, text, text is "<" or ":" or "\"" or "'" or "@" or "-");
        }
        return true;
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
        if (context.WebCurrent is { Lsp: { } lsp } web)
        {
            await completion.ServerListAsync(lsp, trigger, incomplete, web, async (_, _, cancel) => await ItemsAsync(checks, shown, cancel) is { } found
                ? new CodeCompletion.OwnItems(found.Start, found.Items, null) { WordCharacters = found.Characters } : null,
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
        try
        {
            if (await ItemsAsync(checks, shown, asked.Token) is not { } own || asked.IsCancellationRequested)
            {
                if (!asked.IsCancellationRequested)
                {
                    completion.Close();
                }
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

    private void Open(Offered own) => completion.Open(new CodeCompletion.Completion(own.Items, own.Start, [], false) { WordCharacters = own.Characters });

    /// <summary>What Passenger offers at a place of a page (<see cref="PageItems"/>), as the list takes it.</summary>
    private sealed record Offered(int Start, IReadOnlyList<CompletionItem> Items, string Characters, bool Alone);

    /// <summary>What goes at the caret of a page as it stands, once it is read; null for nothing of Passenger's own.</summary>
    private async Task<Offered?> ItemsAsync(PageChecks checks, OpenDocument document, CancellationToken cancel)
    {
        int caret = context.Caret;
        TextSnapshot asked = document.Text.Snapshot;
        if (await checks.ReadAsync(document) is not { } read || cancel.IsCancellationRequested || document.Text.Snapshot != asked)
        {
            return null;
        }
        PageItems? found = await BackgroundWork.Run(() => PageItems.At(read.Page, caret, read.Controls, extension => PageChecks.FilesOf(read.Root, extension)), cancel);
        return found is null ? null : new Offered(found.Start, [.. found.Items.Select(Item)], found.WordCharacters, found.Alone);
    }

    /// <summary>An item as the list shows it, before HTML's own.</summary>
    private static CompletionItem Item(PageItem item) => new()
    {
        Label = item.Label,
        Kind = item.Kind switch
        {
            PageItemKind.Directive => CompletionItemKind.Keyword,
            PageItemKind.Control => CompletionItemKind.Class,
            PageItemKind.Event => CompletionItemKind.Event,
            PageItemKind.Value => CompletionItemKind.EnumMember,
            PageItemKind.File => CompletionItemKind.File,
            PageItemKind.Namespace => CompletionItemKind.Module,
            _ => CompletionItemKind.Property,
        },
        // On its row alone where the card tells its declaration, which says as much.
        LabelDetails = item is { Detail: { } beside, Code: not null } ? new CompletionItemLabelDetails(null, beside) : null,
        Said = item is { Detail: { } detail, Code: null } ? Words.Verbatim(detail) : null,
        Documentation = item.Code is { } code ? System.Text.Json.JsonSerializer.SerializeToElement(new { kind = "markdown", value = $"```csharp\n{code}\n```" }) : null,
        SortText = "!" + item.Label,
        InsertText = item.Writes ?? item.Label,
        InsertTextFormat = item.Writes is null ? InsertTextFormat.PlainText : InsertTextFormat.Snippet,
    };

    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (!PageChecks.IsPage(document) || Checks?.Invoke() is not { } checks || await checks.ReadAsync(document) is not { Controls: { } controls } read
            || PageNamed.At(read.Page, offset, controls) is not { } named)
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
