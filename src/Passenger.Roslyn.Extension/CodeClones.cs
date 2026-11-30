using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.GeneratedCodeRecognition;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using static Passenger.Roslyn.Extension.CloneFinding;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>Code clones across the solution's C# documents, generated code left out: runs of whole statements of one block
/// that are the same, or the same but for names and literals, read from each document's syntax with its trivia passed over
/// and found by <see cref="CloneFinding"/>. What a document holds is kept while its text stands.</summary>
public sealed class CodeClones : IExtensionWorkspaceMessageHandler<ClonesAsked, ClonesFound>
{
    /// <summary>The most groups an answer lists, the largest first: those past them are asked for from a group on
    /// (<see cref="ClonesAsked.From"/>), and the answer counts every group found.</summary>
    private const int MostGroups = 1000;

    /// <summary>Each document's statement lists; null for generated code, which is passed over.</summary>
    private static readonly DocumentReadsKept<Statement[][]?> Kept = new();

    public async Task<ClonesFound> ExecuteAsync(ClonesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        List<Read> documents = await ReadAsync(context.Solution, message.Within, cancellationToken).ConfigureAwait(false);
        if (message.Selection is { } selection)
        {
            return await AlikeAsync(context.Solution, documents, selection, cancellationToken).ConfigureAwait(false);
        }
        List<Found> found = Find([.. documents.Select(d => d.Lists)], Math.Max(1, message.Tokens), cancellationToken);
        int from = Math.Clamp(message.From, 0, found.Count);
        List<Found> listed = found.GetRange(from, Math.Min(MostGroups, found.Count - from));
        return new ClonesFound(await DescribedAsync(documents, listed, cancellationToken).ConfigureAwait(false), documents.Count, found.Count);
    }

    /// <summary>A document read: its statement lists, each a block's statements in order.</summary>
    private sealed record Read(Document Document, Statement[][] Lists);

    /// <summary>The C# documents under the paths given, every one where none is, each file once however many projects hold it.</summary>
    private static async Task<List<Read>> ReadAsync(Solution solution, IReadOnlyList<string> within, CancellationToken cancel)
    {
        List<Read> read = [];
        HashSet<string> seen = new(PathNames.Comparer);
        foreach (Project project in solution.Projects)
        {
            if (project.Language != LanguageNames.CSharp)
            {
                continue;
            }
            bool whole = within.Count == 0 || within.Any(p => SamePath(p, project.FilePath));
            List<Document> documents = [.. project.Documents.Where(d => d.FilePath is { } path && (whole || within.Any(p => PathNames.Same(path, p) || PathNames.IsUnder(path, p)))
                && seen.Add(path))];
            IReadOnlyList<Statement[][]?> lists = await Kept.OfAsync(project, documents, ListsAsync, cancel).ConfigureAwait(false);
            for (int i = 0; i < documents.Count; i++)
            {
                if (lists[i] is { } own)
                {
                    read.Add(new Read(documents[i], own));
                }
            }
        }
        return read;
    }

    /// <summary>A document's statement lists with each statement's fingerprints; none for generated code.</summary>
    private static async Task<DocumentReadsKept<Statement[][]?>.Read> ListsAsync(Document document, CancellationToken cancel)
    {
        if (document.Project.Services.GetService<IGeneratedCodeRecognitionService>() is { } recognition
            && await recognition.IsGeneratedCodeAsync(document, cancel).ConfigureAwait(false)
            || await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root)
        {
            return new(null, Bound: false);
        }
        return new(Lists(root, cancel), Bound: false);
    }

    /// <summary>Each group as the answer gives it: whether its runs are the same as written, the share of tokens written
    /// alike in all of them, and each run's place and member.</summary>
    private static async Task<List<CloneGroup>> DescribedAsync(List<Read> documents, List<Found> found, CancellationToken cancel)
    {
        List<CloneGroup> groups = [];
        IReadOnlyList<Statement[][]> lists = [.. documents.Select(d => d.Lists)];
        foreach (Found group in found)
        {
            cancel.ThrowIfCancellationRequested();
            bool exact = group.Runs.Select(r => ExactOf(lists, r)).Distinct().Count() == 1;
            List<SyntaxToken[]> tokens = [];
            List<CloneRun> runs = [];
            foreach (Run run in group.Runs)
            {
                Document document = documents[run.Document].Document;
                SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
                SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
                (int start, int end) = Span(lists, run);
                tokens.Add([.. root.DescendantTokens(TextSpan.FromBounds(start, end)).Where(t => t.Span.Length > 0 && t.SpanStart >= start && t.Span.End <= end)]);
                runs.Add(new CloneRun(document.FilePath!, PlaceAt(text, start), PlaceAt(text, end), MemberOf(root.FindToken(start))));
            }
            groups.Add(new CloneGroup(exact, exact ? 100 : Alike(tokens), group.Count, group.Tokens, runs));
        }
        return groups;
    }

    /// <summary>The percent of token places every run writes alike, of runs whose tokens line up one for one.</summary>
    private static int Alike(List<SyntaxToken[]> runs)
    {
        int count = runs.Min(r => r.Length);
        if (count == 0)
        {
            return 0;
        }
        int same = 0;
        for (int i = 0; i < count; i++)
        {
            string text = runs[0][i].Text;
            if (runs.All(r => r[i].Text == text))
            {
                same++;
            }
        }
        return (int)Math.Floor(100.0 * same / count);
    }

    /// <summary>The runs alike to the statements a selection covers, the selection's run first; any size, as it was chosen.</summary>
    private static async Task<ClonesFound> AlikeAsync(Solution solution, List<Read> documents, CloneRun selection, CancellationToken cancel)
    {
        if (DocumentIdsOf(solution, selection.Path).Select(solution.GetDocument).OfType<Document>().FirstOrDefault() is not { } document
            || await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root)
        {
            return new ClonesFound([], documents.Count, 0, "The selection is in no C# file of the solution");
        }
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        TextSpan span = TextSpan.FromBounds(WrittenPlaces.Offset(text, selection.Start), WrittenPlaces.Offset(text, selection.End));
        if (StatementRun(root, span, chosen: true) is not { Count: > 0 } statements)
        {
            return new ClonesFound([], documents.Count, 0, "The selection is in no statement: Find Clones of Selection compares statements");
        }
        Statement[] asked = Lists(root, cancel).Select(list => Within(list, statements[0].SpanStart, statements[^1].Span.End)).FirstOrDefault(s => s.Length > 0) ?? [];
        if (asked.Length == 0)
        {
            return new ClonesFound([], documents.Count, 0, "The selection is in no statement: Find Clones of Selection compares statements");
        }
        (ulong, ulong) key = new SequenceHashes(asked).Of(0, asked.Length);
        int own = documents.FindIndex(d => d.Document.FilePath is { } path && PathNames.Same(path, document.FilePath ?? string.Empty));
        List<Run> runs = [];
        for (int d = 0; d < documents.Count; d++)
        {
            Statement[][] lists = documents[d].Lists;
            for (int l = 0; l < lists.Length; l++)
            {
                cancel.ThrowIfCancellationRequested();
                SequenceHashes sequence = new(lists[l]);
                for (int first = 0; first + asked.Length <= lists[l].Length; first++)
                {
                    bool overlapsSelection = d == own && lists[l][first].Start < asked[^1].End && asked[0].Start < lists[l][first + asked.Length - 1].End;
                    if (!overlapsSelection && sequence.Of(first, first + asked.Length) == key)
                    {
                        runs.Add(new Run(d, l, first, asked.Length));
                    }
                }
            }
        }
        if (runs.Count == 0)
        {
            return new ClonesFound([], documents.Count, 0);
        }
        // The selection's own run leads its group, read from its document whether or not the search's paths take it in.
        Read selected = new(document, [asked]);
        documents.Add(selected);
        List<Run> group = [new Run(documents.Count - 1, 0, 0, asked.Length), .. Apart(runs)];
        int tokens = asked.Sum(s => s.Tokens);
        List<CloneGroup> described = await DescribedAsync(documents, [new Found(group, asked.Length, tokens)], cancel).ConfigureAwait(false);
        documents.RemoveAt(documents.Count - 1);
        return new ClonesFound(described, documents.Count, described.Count);
    }

    /// <summary>The statements of one list from a start to an end, where it holds a run so.</summary>
    private static Statement[] Within(Statement[] list, int start, int end)
    {
        int first = Array.FindIndex(list, s => s.Start == start);
        int last = Array.FindIndex(list, s => s.End == end);
        return first >= 0 && last >= first ? list[first..(last + 1)] : [];
    }

    /// <summary>The run of whole statements of one block a span covers, trivia aside: those of the innermost block holding
    /// statements wholly inside it. Where it covers none, and <paramref name="chosen"/> (a selection, a caret), the innermost
    /// statement holding it.</summary>
    internal static List<StatementSyntax> StatementRun(SyntaxNode root, TextSpan span, bool chosen)
    {
        SyntaxToken token = root.FindToken(span.Start);
        for (SyntaxNode? node = token.Parent; node is not null; node = node.Parent)
        {
            IEnumerable<StatementSyntax>? statements = StatementsOf(node);
            if (statements is null)
            {
                continue;
            }
            List<StatementSyntax> inside = [.. statements.Where(s => span.Contains(s.Span))];
            if (inside.Count > 0)
            {
                return inside;
            }
        }
        if (!chosen)
        {
            return [];
        }
        return token.Parent?.AncestorsAndSelf().OfType<StatementSyntax>().FirstOrDefault(s => s is not BlockSyntax && s.Span.Contains(span)) is { } holding ? [holding] : [];
    }
}
