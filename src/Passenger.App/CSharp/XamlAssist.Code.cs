using System.Text.Json;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;

namespace Passenger.App.CSharp;

/// <summary>A XAML page's x:Code, answered by the language server as it answers C#: completion, Go to Declaration, Find
/// Usages, Rename and the hover card at a place in a block, asked of Passenger's extension, which writes the blocks into the
/// page's class as its compiler does.</summary>
internal sealed partial class XamlAssist
{
    /// <summary>What completion offers in the x:Code a caret is in, and where its text starts; null outside one, in a file
    /// with no x:Class, or with no server loaded.</summary>
    private async Task<(int Start, IReadOnlyList<(CompletionItem Item, XamlItem Offered)> Items, bool Head)?> CodeItemsAsync(XamlDocument xaml, int caret, CancellationToken cancel)
    {
        if (context.CSharp?.Session is not { IsLoaded: true } session || await xaml.FileAsync() is not { } file || XamlCodeBlocks.At(file, caret) is null
            || Asked(file) is not { } code)
        {
            return null;
        }
        Roslyn.Extension.MauiCompletions? found;
        try
        {
            found = await session.XamlCodeCompletionAsync(file.Path, file.Text, code, caret, cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        return found is null ? null
            : (found.Start, [.. found.Items.Select(i => (new CompletionItem { Label = i.Label, Kind = KindOfTag(i.Kind), Detail = i.Detail, SortText = i.Sort },
                new XamlItem(i.Label, XamlItemKind.Member, i.Insert)))], false);
    }

    /// <summary>Where Go to Declaration goes from a place in x:Code: the symbol's declaration, in the folder's code or in the
    /// x:Code itself, else a library's type decompiled; with why not, where there is none. Null outside x:Code.</summary>
    private async Task<((string Path, TextPosition Position)? Place, Words? Said)?> CodePlaceAsync(XamlDocument xaml, int offset)
    {
        if (await xaml.FileAsync() is not { } file || XamlCodeBlocks.At(file, offset) is null)
        {
            return null;
        }
        if (context.CSharp?.Session is not { IsLoaded: true } session || Asked(file) is not { } code)
        {
            return (null, Refusals.NoDeclaration);
        }
        Roslyn.Extension.NamedSymbol? symbol;
        try
        {
            symbol = await session.XamlCodeSymbolAsync(file.Path, file.Text, code, offset);
        }
        catch (LanguageServerFailed)
        {
            return (null, Refusals.NoDeclaration);
        }
        if (symbol is null)
        {
            return (null, Refusals.NoDeclaration);
        }
        if (symbol is { Path: { } path, At: { } at })
        {
            string canonical = PathNames.Canonical(path);
            return ((canonical, ServerPlaces.PositionOf(context.Editors, canonical, new LspPosition(at.Line, at.Character))), null);
        }
        if (LibraryTarget(file, symbol) is { } target)
        {
            return await XamlPlaceAsync(target, file);
        }
        return (null, AssistWords.DeclaredOutsideCode(Words.Verbatim(symbol.Shown)));
    }

    /// <summary>The C# symbol a place in x:Code names, and the file it is read from with its blocks as the extension is asked
    /// of them; null outside x:Code, in a file with no x:Class, or with no server loaded. The symbol is null where the server
    /// names none.</summary>
    private async Task<(XamlFile File, Roslyn.Extension.XamlCode Code, Roslyn.Extension.NamedSymbol? Symbol)?> CodeSymbolAsync(XamlDocument xaml, int offset)
    {
        if (context.CSharp?.Session is not { IsLoaded: true } session || await xaml.FileAsync() is not { } file || XamlCodeBlocks.At(file, offset) is null
            || Asked(file) is not { } code)
        {
            return null;
        }
        try
        {
            return (file, code, await session.XamlCodeSymbolAsync(file.Path, file.Text, code, offset));
        }
        catch (LanguageServerFailed)
        {
            return (file, code, null);
        }
    }

    /// <summary>Find Usages from a place in x:Code: where the folder's C# and XAML use the symbol it names, the blocks
    /// among them (<see cref="CodeUsesAsync(XamlDocument, int)"/>). False outside x:Code.</summary>
    private async Task<bool> CodeUsagesAsync(XamlDocument xaml, int offset, bool inPopup)
    {
        if (await CodeUsesAsync(xaml, offset) is not { } found)
        {
            return false;
        }
        if (found.Uses.Count == 0)
        {
            context.Say(found.None ?? AssistWords.NoUsagesFound);
            return true;
        }
        context.ShowUsages(AssistWords.UsagesOf(Words.Verbatim(found.Name)), found.Uses, inPopup ? offset : null);
        return true;
    }

    /// <summary>What Find Usages finds from a place in x:Code: the name of the symbol it names and where it is used, as from
    /// its declaration in the folder's C#, the x:Code of its XAML among them; one the blocks declare where they and the
    /// solution's own files name it. With why there are none where the symbol has none to find, or none where no symbol is
    /// named. Null outside x:Code.</summary>
    internal async Task<(string Name, IReadOnlyList<LspLocation> Uses, Words? None)?> CodeUsesAsync(XamlDocument xaml, int offset)
    {
        if (await CodeSymbolAsync(xaml, offset) is not ({ } file, { } code, var symbol))
        {
            return null;
        }
        if (symbol is not { Path: { } path, At: { } at, Id: { } id })
        {
            return (symbol?.Name ?? string.Empty, [], symbol is null ? null : AssistWords.DeclaredOutsideCode(Words.Verbatim(symbol.Shown)));
        }
        string canonical = PathNames.Canonical(path);
        if (!PathNames.Same(canonical, file.Path))
        {
            return (symbol.Name, await DeclaredUsesAsync(new SourcePlace(canonical, at.Line, at.Character)), AssistWords.NoUsagesFound);
        }
        if (context.CSharp?.Session is not { IsLoaded: true } session)
        {
            return (symbol.Name, [], AssistWords.NoUsagesFound);
        }
        Roslyn.Extension.XamlCodeUsesFound? found;
        try
        {
            found = await session.XamlCodeUsesAsync(file.Path, code, id, elsewhere: true);
        }
        catch (LanguageServerFailed)
        {
            found = null;
        }
        TextSnapshot text = TextSnapshot.From(file.Text);
        return (symbol.Name, [.. (found?.Uses ?? []).Select(u => Location(file.Path, text, u.Start, u.End)),
            .. (found?.Elsewhere ?? []).Select(p => new LspLocation(DocumentUris.FromPath(PathNames.Canonical(p.Path)),
                new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character))))], AssistWords.NoUsagesFound);
    }

    /// <summary>What Rename renames from a place in x:Code, and its name: where the folder's C# declares the symbol it names, to
    /// rename from there; or none (a null place) for one the blocks declare, renamed in them (<see cref="CodeRenameAsync(XamlDocument, int, string, string)"/>).
    /// Null at any other place.</summary>
    internal async Task<(string Name, SourcePlace? Declared)?> CodeRenamedAsync(XamlDocument xaml, int offset)
    {
        if (await CodeSymbolAsync(xaml, offset) is not ({ } file, _, { Path: { } path, At: { } at } symbol))
        {
            return null;
        }
        string canonical = PathNames.Canonical(path);
        return PathNames.Same(canonical, file.Path) ? (symbol.Name, null)
            : IsFolderCode(canonical) ? (symbol.Name, new SourcePlace(canonical, at.Line, at.Character)) : null;
    }

    /// <summary>The symbol an x:Code block declares, <paramref name="old"/> at a place in a block, renamed to <paramref name="name"/>
    /// as C#'s Rename renames it, over the page's class with the blocks written in: its declaration and uses in the blocks
    /// and its uses in the folder's C#, as one command of Undo; refused where the name is no C# name, or with no server.</summary>
    internal async Task<RefactorOutcome> CodeRenameAsync(XamlDocument xaml, int offset, string old, string name)
    {
        if (!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(name.StartsWith('@') ? name[1..] : name))
        {
            return RefactorOutcome.Refused(AssistWords.NotFieldName(Words.Verbatim(name)));
        }
        using Asked asked = WorkspaceEdits.Track(context.Editors);
        if (context.CSharp?.Session is not { IsLoaded: true } session || await xaml.FileAsync() is not { } file || Asked(file) is not { } code)
        {
            return RefactorOutcome.Refused(Refusals.NoCSharp);
        }
        // The blocks' places are in the text the file was read from, which the rename's edits name.
        TextSnapshot read = WorkspaceEdits.Answered(context.Editors, asked)(file.Path) ?? TextSnapshot.Empty;
        if (read.ToString() != file.Text)
        {
            return RefactorOutcome.Refused(Refusals.EditedMeanwhile(AssistWords.Renamed, [xaml.Document.Name]));
        }
        Dictionary<string, int?> versions = new(StringComparer.Ordinal);
        Roslyn.Extension.XamlCodeRenamed? renamed;
        try
        {
            foreach (OpenDocument open in context.Editors.Documents.Where(d => d.Language == Languages.Language.CSharp))
            {
                versions[DocumentUris.FromPath(open.Path)] = open.Text.Version;
            }
            renamed = await session.XamlCodeRenameAsync(file.Path, file.Text, code, offset, name);
        }
        catch (LanguageServerFailed failed)
        {
            return RefactorOutcome.Refused(SharedWords.Failed(ActionTitles.Rename.TrimmedEnd('…'), failed.Why));
        }
        if (renamed is null || renamed.Written.Count == 0)
        {
            return new RefactorOutcome(AssistWords.CannotBeRenamed, null, [], []);
        }
        ServerLines lines = ServerLines.Of(read);
        string uri = DocumentUris.FromPath(file.Path);
        List<object> changes = [new
        {
            textDocument = new { uri, version = (int?)null },
            edits = renamed.Written.Select(e => new LspTextEdit(lines.RangeOf(TextRange.FromBounds(e.Start, e.End)), e.Text)).ToList(),
        }];
        foreach (Roslyn.Extension.FileChange changed in renamed.Files)
        {
            string at = DocumentUris.FromPath(PathNames.Canonical(changed.Path));
            changes.Add(new
            {
                textDocument = new { uri = at, version = versions.GetValueOrDefault(at) },
                edits = changed.Edits.Select(e => new LspTextEdit(new LspRange(new LspPosition(e.Start.Line, e.Start.Character), new LspPosition(e.End.Line, e.End.Character)), e.Text)).ToList(),
            });
        }
        JsonElement edit = JsonSerializer.SerializeToElement(new { documentChanges = changes }, Json.Options);
        List<string> dropped = [];
        int files;
        Words named = AssistWords.RenameCommand(Words.Verbatim(old), Words.Verbatim(name));
        using CommandHistory.Recording recording = context.Editors.Commands.Record(named);
        try
        {
            files = TypeRename.Apply(context.Editors, edit, [], asked, dropped, recording).Files;
            await WorkspaceEdits.LandedAsync(recording, said => context.Say(said));
        }
        catch (WorkspaceEditFailed failed)
        {
            return RefactorOutcome.Refused(SharedWords.Failed(ActionTitles.Rename.TrimmedEnd('…'), failed.Why));
        }
        return new RefactorOutcome(dropped.Count > 0 ? Refusals.EditedMeanwhile(AssistWords.Renamed, dropped)
            : files > 1 ? AssistWords.RenamedInFiles(files) : AssistWords.Renamed, null,
            [.. new[] { file.Path }.Concat(renamed.Files.Select(f => PathNames.Canonical(f.Path))).Distinct(PathNames.Comparer).Select(p => new RefactoredFile(p, RefactoredChange.Changed, []))], dropped);
    }

    /// <summary>The hover card of a place in x:Code in Markdown, as C#'s hover gives it of the page's class there; null outside
    /// x:Code, or where the server gives none.</summary>
    private async Task<string?> CodeCardAsync(XamlDocument xaml, int offset)
    {
        if (context.CSharp?.Session is not { IsLoaded: true } session || await xaml.FileAsync() is not { } file || XamlCodeBlocks.At(file, offset) is null
            || Asked(file) is not { } code)
        {
            return null;
        }
        try
        {
            return await session.XamlCodeHoverAsync(file.Path, file.Text, code, offset);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>A file's x:Code as the extension is asked of it; null for none, or a file with no x:Class to put it in.</summary>
    internal static Roslyn.Extension.XamlCode? Asked(XamlFile file) =>
        file.ClassName is { } page && XamlCodeBlocks.In(file) is { Count: > 0 } blocks
            ? new Roslyn.Extension.XamlCode(page, [.. blocks.Select(b => new Roslyn.Extension.XamlCodeBlock(b.Code, b.WrittenOf))])
            : null;
}
