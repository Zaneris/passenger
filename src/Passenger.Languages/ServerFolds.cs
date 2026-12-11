using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>What folds in a file whose language server finds its folds (a Razor file's: its C#, its markup's elements and
/// Razor's own blocks, in Razor's one answer; an HTML file's): none until the server answers for the text as it stands
/// (<see cref="AskAsync"/>), its ranges laid as the editor's own regions are (<see cref="ServerFoldRanges"/>). Between
/// answers the editor carries the regions through each edit.</summary>
public sealed class ServerFolds : IFoldFinder
{
    public IReadOnlyList<FoldRegion> Folds { get; private set; } = [];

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
            FoldList regions = await BackgroundWork.Run(() => ServerFoldRanges.Laid(snapshot, ranges), cancel);
            if (!cancel.IsCancellationRequested && version == text.Version)
            {
                Folds = regions;
                FoldsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (LanguageServerFailed failed) when (!failed.Ended)
        {
            // Asked again at the next pause in typing.
        }
    }
}
