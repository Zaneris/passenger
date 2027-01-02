using System.Text.Json;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>A Razor component's members between its <c>@code</c> block and its code-behind: the server's Extract block to
/// code behind made in the file that is there, and the way back, Move into @code.</summary>
internal sealed partial class CodeActions
{
    /// <summary>What the server's edit takes out of a component into a C# file it makes: the component's text left and the file's;
    /// null for any other edit.</summary>
    private static (string Markup, string Code)? TakenOut(OpenDocument document, JsonElement edit)
    {
        if (!document.Path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        string? made = WorkspaceEdits.Creates(edit).FirstOrDefault(p => p.EndsWith(RazorFiles.Component + ".cs", StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(p).StartsWith(Path.GetFileNameWithoutExtension(document.Path), StringComparison.Ordinal));
        if (made is null)
        {
            return null;
        }
        string code = string.Concat(EditsOf(made).Select(static e => e.NewText));
        TextSnapshot text = document.Text.Snapshot;
        ServerLines lines = ServerLines.Of(text);
        List<TextEdit> taken = [.. EditsOf(document.Path).Select(e => (Start: lines.OffsetOf(e.Range.Start), End: lines.OffsetOf(e.Range.End), e.NewText))
            .OrderBy(static e => e.Start).Select(static e => new TextEdit(e.Start, e.End - e.Start, e.NewText))];
        return code.Length > 0 && taken.Count > 0 ? (TextEdit.Applied(text.ToString(), taken), code) : null;

        IEnumerable<LspTextEdit> EditsOf(string path) =>
            Shapes.WorkspaceEdit(edit).Where(c => c.Operation is null && PathNames.Same(DocumentUris.ToPath(c.Uri), path)).SelectMany(static c => c.Edits);
    }

    /// <summary>The members taken out put in the component's code-behind, the one there or one made and tidied.</summary>
    private async Task<(RefactorOutcome Outcome, bool Applied)> TakeOutAsync(OpenDocument document, (string Markup, string Code) taken, Words what)
    {
        RefactorOutcome made = await MovedCodeAsync(what, document, [], service => service.CodeToBehindAsync(new CodeToBehindAsked(document.Path, taken.Markup, taken.Code)));
        return (made, made.Problem is null && made.Left.Count == 0);
    }

    /// <summary>Move into @code: a code-behind's members in its component's <c>@code</c> block, the file gone to the Trash.</summary>
    internal Task<RefactorOutcome> MoveIntoCodeAsync(OpenDocument behind)
    {
        string razor = behind.Path[..^".cs".Length];
        IndentOptions indent = context.Editors.Find(razor)?.Indentation.Options ?? FileIndent.Of(razor, context.ReadOpenOrDisk(razor));
        return MovedCodeAsync(AssistWords.MoveIntoCode, behind, [behind.Path],
            service => service.BehindToCodeAsync(new BehindToCodeAsked(behind.Path, new IndentedBy(indent.Size, indent.UseTabs, indent.TabWidth))));
    }

    /// <summary>The extension's move of a component's members made as one command, with the files it leaves nothing in deleted.</summary>
    private async Task<RefactorOutcome> MovedCodeAsync(Words what, OpenDocument document, IReadOnlyList<string> emptied, Func<CSharpService, Task<CodeMoved>> ask)
    {
        if (context.CSharp is not { } service)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(what, context.WhyNoCSharp));
        }
        context.Now(document);
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        CodeMoved moved;
        try
        {
            moved = await ask(service);
        }
        catch (LanguageServerFailed failed)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(what, failed.Why));
        }
        if (moved.Made.Problem is { } problem)
        {
            return RefactorOutcome.Refused(Refusals.NotApplied(what, problem.Said));
        }
        RefactorOutcome made = await ApplyEditAsync(RoslynExtension.WorkspaceEdit(moved.Made, emptied), asked, what, what);
        return made.Problem is null && moved is { Path: { } path, At: { } at } ? made with { GoesTo = (PathNames.Canonical(path), new LspPosition(at.Line, at.Character)) } : made;
    }

    /// <summary>Goes where a change made for a person moved what they were in, if it did.</summary>
    private void Follow(RefactorOutcome made)
    {
        if (made.GoesTo is ({ } path, { } at))
        {
            context.Navigate((path, ServerPlaces.PositionOf(context.Editors, path, at)));
        }
    }
}
