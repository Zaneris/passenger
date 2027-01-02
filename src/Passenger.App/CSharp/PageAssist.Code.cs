using Passenger.App.WebForms;
using Passenger.App.Workspace;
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
    private static bool IsIn(PageRead read, int offset) => read.Code?.Holds(offset) == true;

    /// <summary>What the server completes at the caret of a page's code; the list closed where it has nothing.</summary>
    private async Task<bool> CompleteCodeAsync(PageChecks checks, OpenDocument shown, string? trigger, bool incomplete)
    {
        CancellationTokenSource asked = completion.Asking();
        int caret = context.Caret;
        TextSnapshot text = shown.Text.Snapshot;
        try
        {
            CodeCompletion.Completion? found = await checks.ReadAsync(shown) is { Code: { } code } ? await code.CompleteAsync(context, this, caret, asked.Token) : null;
            if (await OvertakenAsync(context, shown, text, asked, trigger, incomplete) is { } overtaken)
            {
                return overtaken;
            }
            creates = null;
            completion.OpenOrClose(found);
        }
        catch (OperationCanceledException)
        {
            // Asked for anew.
        }
        return true;
    }

    public Task<SignatureHelp?>? SignaturesAsync(OpenDocument document, int offset, bool asked, CancellationToken cancel) =>
        PageChecks.IsPage(document) && IsInCode(document, document.Text.Snapshot, offset) ? CodeSignaturesAsync(document, offset, asked, cancel) : null;

    private async Task<SignatureHelp?> CodeSignaturesAsync(OpenDocument document, int offset, bool asked, CancellationToken cancel) =>
        Checks?.Invoke() is { } checks && await checks.ReadAsync(document) is { Code: { } code } ? await code.SignaturesAsync(context, offset, asked, cancel) : null;

    /// <summary>Where a symbol a page's code names is declared, a library's by the page's types.</summary>
    private Task<Declared> DeclaredInCodeAsync(OpenDocument document, PageRead read, Roslyn.Extension.NamedSymbol named) =>
        ServedCode.DeclaredAsync(context, named, read.Controls is { } controls && XamlAssist.LibraryTarget(controls.Types, named) is { Type: { } type } target
            ? () => xaml.TypePlaceAsync(type, target.Member, controls.Types.AssemblyName, document.Path) : null);
}
