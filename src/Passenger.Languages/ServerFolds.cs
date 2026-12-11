using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>What folds in a file whose language server finds its folds (a Razor file's: its C#, its markup's elements and
/// Razor's own blocks, in Razor's one answer; an HTML, CSS, SCSS, Less, JavaScript or TypeScript file's): none until the
/// server answers for the text as it stands (<see cref="AskAsync"/>), its ranges laid as the editor's own regions are
/// (<see cref="ServerFoldRanges"/>), beside the runs of line comments its grammar reads (<see cref="CommentRun"/>), which
/// stand in for the server's own of those lines. Between answers both are carried through each edit.</summary>
public sealed class ServerFolds : IFoldFinder, IDisposable
{
    private readonly TextDocument document;
    private readonly string? lineComment;
    private readonly IFoldFinder? commentRuns;

    /// <summary>The server's last answer, laid, carried through the edits since.</summary>
    private FoldList answered = FoldList.Empty;

    /// <summary>The grammar's last runs of line comments, carried through the edits since.</summary>
    private FoldList runs = FoldList.Empty;

    /// <param name="document">The file's text, through whose edits the regions are carried between answers.</param>
    /// <param name="lineComment">What begins the language's line comment, whose runs the server's comment ranges leave to
    /// <paramref name="commentRuns"/>; null for a language with none.</param>
    /// <param name="commentRuns">What finds the file's runs of line comments: its grammar's; null for none.</param>
    public ServerFolds(TextDocument document, string? lineComment = null, IFoldFinder? commentRuns = null)
    {
        this.document = document;
        this.lineComment = lineComment;
        this.commentRuns = commentRuns;
        document.Changed += Carry;
        if (commentRuns is not null)
        {
            runs = FoldList.Of(commentRuns.Folds);
            commentRuns.FoldsChanged += TakeRuns;
        }
        Folds = runs;
    }

    public IReadOnlyList<FoldRegion> Folds { get; private set; }

    public event EventHandler? FoldsChanged;

    /// <summary>Asks the server what folds in the text as it stands and takes its answer, laid out off the window's thread,
    /// unless the text moved on meanwhile; from the window's thread, where the regions are told. An answer the server can't
    /// give leaves the regions carried through the edits standing until the next.</summary>
    public async Task AskAsync(LspDocument lsp, TextDocument text, CancellationToken cancel)
    {
        try
        {
            (IReadOnlyList<LspFoldingRange> ranges, int version) = await lsp.FoldingRangesAsync(cancel);
            if (cancel.IsCancellationRequested || version != text.Version)
            {
                return;
            }
            TextSnapshot snapshot = text.Snapshot;
            FoldList regions = await BackgroundWork.Run(() => ServerFoldRanges.Laid(snapshot, ranges, lineComment), cancel);
            if (!cancel.IsCancellationRequested && version == text.Version)
            {
                answered = regions;
                Tell();
            }
        }
        catch (LanguageServerFailed failed) when (!failed.Ended)
        {
            // Asked again at the next pause in typing.
        }
    }

    public void Dispose()
    {
        document.Changed -= Carry;
        if (commentRuns is not null)
        {
            commentRuns.FoldsChanged -= TakeRuns;
        }
    }

    private void Carry(object? sender, DocumentChangedEventArgs change)
    {
        answered = answered.Through(change.Edits);
        runs = runs.Through(change.Edits);
    }

    /// <summary>The grammar's runs, which it tells only for the text as it stands.</summary>
    private void TakeRuns(object? sender, EventArgs e)
    {
        runs = FoldList.Of(commentRuns!.Folds);
        Tell();
    }

    /// <summary>The server's regions and the grammar's runs as one list, in order of where they start, the wider first of two
    /// starting together; a run whose last line a server's region begins on (<c>// #region</c>) ending with the line before,
    /// so that line shows to fold, and passed over where that leaves it one line.</summary>
    private void Tell()
    {
        if (runs.Count == 0)
        {
            Folds = answered;
        }
        else if (answered.Count == 0)
        {
            Folds = runs;
        }
        else
        {
            HashSet<int> begun = [.. answered.Select(r => r.Start)];
            TextSnapshot text = document.Snapshot;
            List<FoldRegion> both = new(answered.Count + runs.Count);
            int a = 0;
            int r = 0;
            while (a < answered.Count || r < runs.Count)
            {
                bool server = r == runs.Count || a < answered.Count
                    && (answered[a].Start < runs[r].Start || answered[a].Start == runs[r].Start && answered[a].End >= runs[r].End);
                FoldRegion region = server ? answered[a++] : runs[r++];
                if (!server && begun.Contains(region.End))
                {
                    int before = text.GetLineFromOffset(region.End) - 1;
                    if (before <= text.GetLineFromOffset(region.Start))
                    {
                        continue;
                    }
                    region = region with { End = text.GetLine(before).End };
                }
                both.Add(region);
            }
            Folds = FoldList.Of(both);
        }
        FoldsChanged?.Invoke(this, EventArgs.Empty);
    }
}
