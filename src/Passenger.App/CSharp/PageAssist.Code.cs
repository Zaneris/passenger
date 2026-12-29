using Passenger.App.WebForms;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.App.CSharp;

/// <summary>The C# in a Web Forms page, its <c>&lt;% %&gt;</c> and its scripts, answered by the language server as it answers C#: completion, Go
/// to Declaration, the hover card and Parameter Info, asked of Passenger's extension, which writes the code into a class
/// deriving from the page's, as ASP.NET does (<see cref="PageScript"/>).</summary>
internal sealed partial class PageAssist : IServedSignatures
{
    /// <summary>How far before the caret a mark that begins code is looked for as it is typed in.</summary>
    private const int CodeReach = 16 * 1024;

    /// <summary>Whether a place is in a page's C#, by the text near it as it is typed: past a mark that begins code and before the one that ends it,
    /// or in a script as last read. A directive, a comment and a value of the configuration's are none.</summary>
    private bool IsInCode(OpenDocument document, TextSnapshot page, int caret)
    {
        int from = Math.Max(0, caret - CodeReach);
        string before = page.GetText(from, caret - from);
        int begins = before.LastIndexOf("<%", StringComparison.Ordinal);
        if (begins >= 0 && begins > before.LastIndexOf("%>", StringComparison.Ordinal))
        {
            return before.AsSpan(begins + 2).TrimStart() is not ['@' or '$', ..] && !before.AsSpan(begins + 2).StartsWith("--") && Checks?.Invoke()?.IsBasic(document) != true;
        }
        return Checks?.Invoke()?.IsInScript(document, caret) == true;
    }

    /// <summary>Whether a place is in the C# the server is asked of, as a page was read.</summary>
    private static bool IsIn(PageRead read, int offset) => read.Code?.Blocks.Any(b => b.WrittenOf[0] <= offset && offset <= b.WrittenOf[^1]) == true;

    /// <summary>What the server completes at the caret of a page's code; the list closed where it has nothing.</summary>
    private async Task<bool> CompleteCodeAsync(PageChecks checks, OpenDocument shown, string? trigger, bool incomplete)
    {
        CancellationTokenSource asked = completion.Asking();
        int caret = context.Caret;
        TextSnapshot text = shown.Text.Snapshot;
        try
        {
            Roslyn.Extension.MauiCompletions? found = context.CSharp?.Session is { IsLoaded: true } session && await checks.ReadAsync(shown) is { Code: { } code } read && IsIn(read, caret)
                ? await session.XamlCodeCompletionAsync(shown.Path, read.Page.Text, code, caret, asked.Token) : null;
            if (await OvertakenAsync(context, shown, text, asked, trigger, incomplete) is { } overtaken)
            {
                return overtaken;
            }
            if (found is not { Items.Count: > 0 })
            {
                completion.Close();
                return true;
            }
            creates = null;
            completion.Open(new CodeCompletion.Completion([.. found.Items.Select(i => new CompletionItem { Label = i.Label, Kind = XamlAssist.KindOfTag(i.Kind), Said = i.Detail, SortText = i.Sort, InsertText = i.Insert })],
                found.Start, [], false) { Own = this });
        }
        catch (LanguageServerFailed)
        {
            completion.Close();
        }
        catch (OperationCanceledException)
        {
            // Asked for anew.
        }
        return true;
    }

    public Task<SignatureHelp?>? SignaturesAsync(OpenDocument document, int offset, CancellationToken cancel) =>
        PageChecks.IsPage(document) && IsInCode(document, document.Text.Snapshot, offset) ? CodeSignaturesAsync(document, offset, cancel) : null;

    private async Task<SignatureHelp?> CodeSignaturesAsync(OpenDocument document, int offset, CancellationToken cancel)
    {
        if (context.CSharp?.Session is not { IsLoaded: true } session || Checks?.Invoke() is not { } checks || await checks.ReadAsync(document) is not { Code: { } code } read || !IsIn(read, offset))
        {
            return null;
        }
        try
        {
            return await session.XamlCodeSignaturesAsync(document.Path, read.Page.Text, code, offset, cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>The symbol a place of a page's code names, and where its name starts there; null outside the code, or where the server names
    /// none.</summary>
    private async Task<(Roslyn.Extension.NamedSymbol Named, int Start)?> CodeSymbolAsync(OpenDocument document, PageRead read, int offset)
    {
        if (read.Code is not { } code || !IsIn(read, offset) || context.CSharp?.Session is not { IsLoaded: true } session)
        {
            return null;
        }
        try
        {
            return await session.XamlCodeSymbolAsync(document.Path, read.Page.Text, code, offset) is { } named ? (named, TextNavigation.WordAt(TextSnapshot.From(read.Page.Text), offset).Start) : null;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>Where a symbol a page's code names is declared: in the folder's C#, or a library's type or member; else why nowhere.</summary>
    private async Task<Declared> DeclaredInCodeAsync(OpenDocument document, PageRead read, Roslyn.Extension.NamedSymbol named)
    {
        (string Path, TextPosition Position)? place = null;
        Words? said = AssistWords.DeclaredOutsideCode(Words.Verbatim(named.Shown));
        if (named is { Path: { } path, At: { } at })
        {
            string canonical = PathNames.Canonical(path);
            place = (canonical, ServerPlaces.PositionOf(context.Editors, canonical, new LspPosition(at.Line, at.Character)));
        }
        else if (read.Controls is { } controls && XamlAssist.LibraryTarget(controls.Types, named) is { Type: { } type } target)
        {
            (place, said) = await xaml.TypePlaceAsync(type, target.Member, controls.Types.AssemblyName, document.Path);
        }
        return place is { } reached ? new Declared(Declared.Served([reached], ServerPlaces.Texts(context.Editors)), Refusals.NoDeclaration) : new Declared([], said ?? Refusals.NoDeclaration);
    }

    private async Task<string?> CodeCardAsync(OpenDocument document, PageRead read, int offset)
    {
        if (read.Code is not { } code || context.CSharp?.Session is not { IsLoaded: true } session)
        {
            return null;
        }
        try
        {
            return await session.XamlCodeHoverAsync(document.Path, read.Page.Text, code, offset);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }
}
