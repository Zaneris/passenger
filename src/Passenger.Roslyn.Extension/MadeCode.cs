using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Roslyn.LanguageServer.Protocol;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The files of a project's own that source generators' code is made from (a Razor component's markup), as the
/// code's line directives map it there: a span of the code taken to the same text in the file, where the file holds it so,
/// and a change of the code taken there, where the file holds what it replaces. Change Signature, Move to Namespace and a
/// server's own edits reaching the code all place their changes so.</summary>
internal static class MadeCode
{
    /// <summary>The span of a file of the project's own that a span of a generator's code is written from, by the code's line
    /// directives, where that file holds the same text there; null where it is none.</summary>
    public static async Task<(AdditionalDocument File, SourceText Text, TextSpan Span)?> SourceOfAsync(Solution solution, SourceGeneratedDocument generated, TextSpan span,
        CancellationToken cancel)
    {
        SyntaxTree tree = (await generated.GetSyntaxTreeAsync(cancel).ConfigureAwait(false))!;
        FileLinePositionSpan mapped = tree.GetMappedLineSpan(span, cancel);
        if (!mapped.HasMappedPath
            || DocumentIdsOf(solution, MappedPath(tree, mapped.Path)).Select(solution.GetAdditionalDocument).OfType<AdditionalDocument>().FirstOrDefault() is not { FilePath: { } } file)
        {
            return null;
        }
        SourceText text = await file.GetTextAsync(cancel).ConfigureAwait(false);
        if (OffsetOf(text, mapped.StartLinePosition) is not { } start || OffsetOf(text, mapped.EndLinePosition) is not { } end || end < start)
        {
            return null;
        }
        TextSpan at = TextSpan.FromBounds(start, end);
        return text.ToString(at) == (await generated.GetTextAsync(cancel).ConfigureAwait(false)).ToString(span) ? (file, text, at) : null;
    }

    /// <summary>Where a change of a generator's code replacing a span goes in the file the code is made from: the span the
    /// file holds as the code does, an insertion placed by a character beside it the file holds so too; null where none.</summary>
    public static async Task<(AdditionalDocument File, SourceText Text, TextSpan Span)?> ChangedAtAsync(Solution solution, SourceGeneratedDocument generated, TextSpan span,
        CancellationToken cancel)
    {
        if (!span.IsEmpty)
        {
            return await SourceOfAsync(solution, generated, span, cancel).ConfigureAwait(false);
        }
        int length = (await generated.GetTextAsync(cancel).ConfigureAwait(false)).Length;
        if (span.Start > 0 && await SourceOfAsync(solution, generated, TextSpan.FromBounds(span.Start - 1, span.Start), cancel).ConfigureAwait(false) is { } after)
        {
            return (after.File, after.Text, new TextSpan(after.Span.End, 0));
        }
        return span.Start < length && await SourceOfAsync(solution, generated, new TextSpan(span.Start, 1), cancel).ConfigureAwait(false) is { } before
            ? (before.File, before.Text, new TextSpan(before.Span.Start, 0))
            : null;
    }

    /// <summary>Where a span of a generator's code shows in the file of the project's own it is written from: the same text
    /// there where its line directives map it so (<see cref="SourceOfAsync"/>), else, as a directive naming a line alone
    /// stands for every line of code after it (MAUI's for a XAML element's or attribute's), the line the directive covering
    /// the span names, at the first place that line holds the span's text, else at its first character that is no white
    /// space; null where no directive names a file of the project's.</summary>
    public static async Task<(AdditionalDocument File, LinePosition At)?> ShownAtAsync(Solution solution, SourceGeneratedDocument generated, TextSpan span,
        CancellationToken cancel)
    {
        if (await SourceOfAsync(solution, generated, span, cancel).ConfigureAwait(false) is { } source)
        {
            return (source.File, source.Text.Lines.GetLinePosition(source.Span.Start));
        }
        SyntaxTree tree = (await generated.GetSyntaxTreeAsync(cancel).ConfigureAwait(false))!;
        SourceText code = await generated.GetTextAsync(cancel).ConfigureAwait(false);
        LinePosition start = code.Lines.GetLinePosition(span.Start);
        if (tree.GetLineMappings(cancel).Where(m => !m.IsHidden && m.Span.Start <= start && start <= m.Span.End).Select(m => m.MappedSpan).FirstOrDefault() is not
                { HasMappedPath: true } mapped
            || DocumentIdsOf(solution, MappedPath(tree, mapped.Path)).Select(solution.GetAdditionalDocument).OfType<AdditionalDocument>().FirstOrDefault() is not { FilePath: { } } file)
        {
            return null;
        }
        SourceText text = await file.GetTextAsync(cancel).ConfigureAwait(false);
        int line = mapped.StartLinePosition.Line;
        if (line >= text.Lines.Count)
        {
            return null;
        }
        string written = text.Lines[line].ToString();
        string named = code.ToString(span);
        int at = named.Length > 0 && written.IndexOf(named, StringComparison.Ordinal) is >= 0 and int found ? found : written.Length - written.TrimStart().Length;
        return (file, new LinePosition(line, at));
    }

    /// <summary>A line and character's offset in a text, null where the text has no such place.</summary>
    public static int? OffsetOf(SourceText text, LinePosition position) =>
        position.Line < text.Lines.Count && position.Character <= text.Lines[position.Line].End - text.Lines[position.Line].Start
            ? text.Lines[position.Line].Start + position.Character
            : null;
}

/// <summary>Where spans of source generators' documents show in the files of the projects' own their code is written from
/// (<see cref="MadeCode.ShownAtAsync"/>), as a problem the server finds in that code is shown; a span of a document no
/// generator made, or written from no such file, is placed nowhere.</summary>
public sealed class MadePlaces : IExtensionWorkspaceMessageHandler<MadePlacesAsked, MadePlacesFound>
{
    public async Task<MadePlacesFound> ExecuteAsync(MadePlacesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        Dictionary<string, SourceGeneratedDocument?> documents = new(StringComparer.Ordinal);
        List<MadePlace?> places = [];
        foreach (UriSpan asked in message.Places)
        {
            if (!documents.TryGetValue(asked.Uri, out SourceGeneratedDocument? made))
            {
                documents[asked.Uri] = made = (await solution.GetTextDocumentsAsync(new DocumentUri(asked.Uri), cancellationToken).ConfigureAwait(false))
                    .OfType<SourceGeneratedDocument>().FirstOrDefault();
            }
            if (made is null)
            {
                places.Add(null);
                continue;
            }
            SourceText code = await made.GetTextAsync(cancellationToken).ConfigureAwait(false);
            int start = Changes.OffsetIn(code, asked.Start);
            TextSpan span = TextSpan.FromBounds(start, Math.Max(start, Changes.OffsetIn(code, asked.End)));
            places.Add(await MadeCode.ShownAtAsync(solution, made, span, cancellationToken).ConfigureAwait(false) is { } shown
                ? new MadePlace(shown.File.FilePath!, PlaceOf(shown.At))
                : null);
        }
        return new MadePlacesFound(places);
    }
}

/// <summary>A server's edits of what source generators made (a Razor component's code, which no file on disk holds) taken to
/// the files that code is made from, each placed by <see cref="MadeCode.ChangedAtAsync"/>, edits of one place in two of a
/// generator's documents written once: a document's edit placed nowhere, or two placed over each other otherwise, refuses
/// them all, naming where. A document no generator made is not taken, for the edit's applier to judge.</summary>
public sealed class MadeEdits : IExtensionWorkspaceMessageHandler<MadeEditsAsked, MadeEditsPlaced>
{
    public async Task<MadeEditsPlaced> ExecuteAsync(MadeEditsAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        Dictionary<string, (SourceText Text, Dictionary<TextSpan, string> Edits)> files = new(PathNames.Comparer);
        List<string> taken = [];
        foreach (MadeDocumentEdits document in message.Documents)
        {
            if (await FindAsync(solution, document.Uri, cancellationToken).ConfigureAwait(false) is not { } made)
            {
                continue;
            }
            taken.Add(document.Uri);
            SourceText code = await made.GetTextAsync(cancellationToken).ConfigureAwait(false);
            foreach (Edit edit in document.Edits)
            {
                TextSpan span = TextSpan.FromBounds(Changes.OffsetIn(code, edit.Start), Changes.OffsetIn(code, edit.End));
                if (await MadeCode.ChangedAtAsync(solution, made, span, cancellationToken).ConfigureAwait(false) is not { } at)
                {
                    return await RefusedAsync(made, span, cancellationToken).ConfigureAwait(false);
                }
                if (!files.TryGetValue(at.File.FilePath!, out (SourceText Text, Dictionary<TextSpan, string> Edits) file))
                {
                    files[at.File.FilePath!] = file = (at.Text, []);
                }
                // The same edit made of two of the generator's copies of one place is one edit; any other meeting it is no place.
                if (file.Edits.TryGetValue(at.Span, out string? other) ? other != edit.Text : file.Edits.Keys.Any(k => k.OverlapsWith(at.Span) || k.Start == at.Span.Start))
                {
                    return await RefusedAsync(made, span, cancellationToken).ConfigureAwait(false);
                }
                file.Edits[at.Span] = edit.Text;
            }
        }
        return new MadeEditsPlaced([.. files.Select(f => new FileChange(f.Key, Created: false,
            [.. f.Value.Edits.OrderBy(e => e.Key.Start).Select(e => new Edit(PlaceAt(f.Value.Text, e.Key.Start), PlaceAt(f.Value.Text, e.Key.End), e.Value))]))], taken, null);
    }

    /// <summary>The answer refusing every edit for one of a generator's document placed in no file: where the code's line
    /// directives say it is from, else the document's own place.</summary>
    private static async Task<MadeEditsPlaced> RefusedAsync(SourceGeneratedDocument made, TextSpan span, CancellationToken cancel)
    {
        SyntaxTree tree = (await made.GetSyntaxTreeAsync(cancel).ConfigureAwait(false))!;
        FileLinePositionSpan mapped = tree.GetMappedLineSpan(span, cancel);
        (string file, int line) = mapped.HasMappedPath ? (mapped.Path, mapped.StartLinePosition.Line) : (made.HintName, tree.GetLineSpan(span, cancel).StartLinePosition.Line);
        return new MadeEditsPlaced([], [], Wordings.MadeChangeUnplaced(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(file)}:{line + 1}")));
    }

    /// <summary>The generator's document a URI names: one of the server's own scheme, or a path no file on disk is that a
    /// generator gives its document.</summary>
    private static async Task<SourceGeneratedDocument?> FindAsync(Solution solution, string uri, CancellationToken cancel)
    {
        if ((await solution.GetTextDocumentsAsync(new DocumentUri(uri), cancel).ConfigureAwait(false)).OfType<SourceGeneratedDocument>().FirstOrDefault() is { } named)
        {
            return named;
        }
        if (!System.Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) || !parsed.IsFile)
        {
            return null;
        }
        foreach (Project project in solution.Projects)
        {
            foreach (SourceGeneratedDocument document in await project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false))
            {
                if (SamePath(document.FilePath, parsed.LocalPath))
                {
                    return document;
                }
            }
        }
        return null;
    }
}
