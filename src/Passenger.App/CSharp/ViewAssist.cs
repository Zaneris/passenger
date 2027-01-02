using Passenger.App.WebForms;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Pages;

namespace Passenger.App.CSharp;

/// <summary>The C# in a view of .NET Framework's Razor (ASP.NET MVC 5's .cshtml), as its class has it (<see cref="ViewChecks"/>): completion, Go
/// to Declaration, Find Usages, Rename, the hover card and Parameter Info. Anywhere else in a view it passes to HTML's server.</summary>
internal sealed partial class ViewAssist(AssistContext context, CodeCompletion completion, CodeNavigation navigation, CodeActions actions, XamlAssist xaml) : LanguageAssist, IServedSignatures, INamesCode
{
    /// <summary>The session's reading of the open views.</summary>
    public Func<ViewChecks?>? Checks { get; set; }

    private static bool IsInCode(OpenDocument document, int offset) => ViewChecks.IsView(document) && ViewCode.IsCode(document.Text.Snapshot.ToString(), offset);

    /// <summary>What Passenger is asked of a view: its reading, where the file is one.</summary>
    private ViewChecks? ChecksOf(OpenDocument? document) => document is not null && ViewChecks.IsView(document) ? Checks?.Invoke() : null;

    public override bool Typed(string text)
    {
        if (context.Editors.Active is not { } shown || !IsInCode(shown, context.Caret))
        {
            return false;
        }
        OpenOnName(context, completion, text, text is "." or "@" || text is "\"" && IsInString(shown.Text.Snapshot, context.Caret));
        return true;
    }

    /// <summary>Whether a place of a view's C# is in a string, by the quotes before it on its line.</summary>
    private static bool IsInString(TextSnapshot view, int offset)
    {
        int start = view.GetLineStart(view.GetLineFromOffset(offset)), quotes = 0;
        string before = view.GetText(start, offset - start);
        int code = Math.Max(0, before.LastIndexOf('@'));
        for (int i = code; i < before.Length; i++)
        {
            quotes += before[i] == '"' && (i == 0 || before[i - 1] != '\\') ? 1 : 0;
        }
        return quotes % 2 == 1;
    }

    public override async Task<bool> CompleteAsync(string? trigger, bool incomplete)
    {
        if (context.Editors.Active is not { } shown || ChecksOf(shown) is not { } checks || !IsInCode(shown, context.Caret))
        {
            return false;
        }
        CancellationTokenSource asked = completion.Asking();
        int caret = context.Caret;
        TextSnapshot text = shown.Text.Snapshot;
        try
        {
            CodeCompletion.Completion? found = await checks.ReadAsync(shown, caret) is not { } code ? null
                : IsInString(text, caret) ? await NamesAtAsync(checks, code, caret) : await code.CompleteAsync(context, this, caret, asked.Token);
            if (await OvertakenAsync(context, shown, text, asked, trigger, incomplete) is { } overtaken)
            {
                return overtaken;
            }
            completion.OpenOrClose(found);
        }
        catch (OperationCanceledException)
        {
            // Asked for anew.
        }
        return true;
    }

    /// <summary>What may stand in the string at a place where it names an action, a controller or a view; null for any other string.</summary>
    private async Task<CodeCompletion.Completion?> NamesAtAsync(ViewChecks checks, ServedCode code, int caret)
    {
        if (await checks.NamesAsync(code, caret) is not { } found || found.Names.FirstOrDefault(n => n.Start <= caret && caret <= n.End) is not { } name)
        {
            return null;
        }
        bool isView = name.Kind is Roslyn.Extension.RazorNameKind.View or Roslyn.Extension.RazorNameKind.Layout;
        IReadOnlyList<string> offered = isView ? await BackgroundWork.Run(() => ViewPlace.Of(code.Path)?.Offered(name.Kind == Roslyn.Extension.RazorNameKind.Layout) ?? []) : found.Offered;
        CompletionItemKind kind = isView ? CompletionItemKind.File : name.Kind == Roslyn.Extension.RazorNameKind.Action ? CompletionItemKind.Method : CompletionItemKind.Class;
        return offered.Count == 0 ? null : new CodeCompletion.Completion([.. offered.Select(o => new CompletionItem { Label = o, Kind = kind })], name.Start, [], false) { Own = this, WordCharacters = "~/._-" };
    }

    public override void Commit(CompletionItem item, int start) =>
        WriteOver(context, completion, TextRange.FromBounds(start, Math.Max(start, context.Caret)), item.InsertText ?? item.Label, snippet: false, reopen: false);

    public Task<SignatureHelp?>? SignaturesAsync(OpenDocument document, int offset, bool asked, CancellationToken cancel) => IsInCode(document, offset) ? CodeSignaturesAsync(document, offset, asked, cancel) : null;

    private async Task<SignatureHelp?> CodeSignaturesAsync(OpenDocument document, int offset, bool asked, CancellationToken cancel) =>
        ChecksOf(document) is { } checks && await checks.ReadAsync(document) is { } code ? await code.SignaturesAsync(context, offset, asked, cancel) : null;

    public override async Task<bool> HoverAsync(IHoverCard card, OpenDocument document, int offset, CancellationToken cancel)
    {
        if (ChecksOf(document) is not { } checks || await checks.ReadAsync(document) is not { } code || !code.Holds(offset))
        {
            return false;
        }
        if (await code.CardAsync(context, offset) is { } said && !cancel.IsCancellationRequested)
        {
            card.AddHover(said);
        }
        return true;
    }

    public override Task<Action?> DefinitionAsync(int offset) => GoToDeclarationAsync(context, navigation, offset);

    public override async Task<Declared?> DeclaredAsync(OpenDocument document, int offset)
    {
        if (ChecksOf(document) is not { } checks || await checks.ReadAsync(document) is not { } code || !code.Holds(offset))
        {
            return null;
        }
        if (IsInString(document.Text.Snapshot, offset))
        {
            Roslyn.Extension.RazorViewName? name = await NameAtAsync(checks, code, offset);
            return name is { Declared: { } declared } ? await ServedCode.DeclaredAsync(context, declared, () => LibraryAsync(document.Path, declared))
                : name is { Kind: Roslyn.Extension.RazorNameKind.View or Roslyn.Extension.RazorNameKind.Layout } && await BackgroundWork.Run(() => ViewPlace.Of(document.Path)?.Find(name.Value)) is { } view
                    ? new Declared(Declared.Served([(view, new TextPosition(0, 0))], ServerPlaces.Texts(context.Editors)), Refusals.NoDeclaration) : null;
        }
        return await code.SymbolAsync(context, offset) is ({ } named, _) ? await ServedCode.DeclaredAsync(context, named, () => LibraryAsync(document.Path, named)) : null;
    }

    /// <summary>Where the server declares a library's type or member a view's C# names, asked of the view's project.</summary>
    private async Task<((string Path, TextPosition Position)? Place, Words? Said)> LibraryAsync(string view, Roslyn.Extension.NamedSymbol named)
    {
        if (named.Id is { } id && PageSymbol.Of(id) is { } symbol && context.CSharp is { } csharp
            && await csharp.LibraryDeclaredAsync(view, symbol.Type, symbol.Kind == 'T' ? null : symbol.Name, symbol.Kind == 'T' ? null : symbol.Kind.ToString(), id) is { } place)
        {
            string path = DocumentUris.ToPath(place.Uri);
            return ((path, ServerPlaces.PositionOf(context.Editors, path, place.Range.Start)), null);
        }
        return (null, AssistWords.DeclaredOutsideCode(Words.Verbatim(named.Shown)));
    }

    public (int At, string Line) ImportOf(string text, string name)
    {
        // After the directives the view begins with.
        int at = 0;
        foreach (ViewPiece piece in ViewCode.Read(text).TakeWhile(p => p.Kind is ViewPieceKind.Directive or ViewPieceKind.Comment))
        {
            at = piece.Kind == ViewPieceKind.Directive && text.IndexOf('\n', piece.End) is >= 0 and int ends ? ends + 1 : at;
        }
        return (at, $"@using {name}");
    }

    public async Task<ServedCode?> CodeAsync(OpenDocument document) => ChecksOf(document) is { } checks ? await checks.ReadAsync(document) : null;

    public async Task<(string Name, int Start, SourcePlace Declared)?> NamedAtAsync(OpenDocument document, int offset)
    {
        if (ChecksOf(document) is not { } checks || await checks.ReadAsync(document) is not { } code)
        {
            return null;
        }
        // An action or a controller by the string that names it, where it goes by its method's own name.
        return !IsInString(document.Text.Snapshot, offset) ? await code.NamedAsync(context, offset)
            : await NameAtAsync(checks, code, offset) is { Declared: { Path: { } path, At: { } at } declared } name && declared.Name == name.Value ? (name.Value, name.Start, new SourcePlace(PathNames.Canonical(path), at.Line, at.Character)) : null;
    }

    private static async Task<Roslyn.Extension.RazorViewName?> NameAtAsync(ViewChecks checks, ServedCode code, int offset) =>
        (await checks.NamesAsync(code, null))?.Names.FirstOrDefault(n => n.Start <= offset && offset <= n.End);

    public override async Task<bool> UsagesAsync(int offset, bool inPopup) =>
        context.Editors.Active is { } shown && ViewChecks.IsView(shown) && await xaml.ShowNamedUsesAsync(this, shown, offset, inPopup);

    public override bool Rename(int caret)
    {
        if (context.Editors.Active is not { } shown || !IsInCode(shown, caret))
        {
            return false;
        }
        IdeErrors.Observe(actions.AskNamedRenameAsync(this, shown, caret, AssistWords.CannotBeRenamed));
        return true;
    }
}
