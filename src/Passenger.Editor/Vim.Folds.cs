using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The z commands over the folds the view holds (the editor's own regions): zo, zO, zc, zC, za, zA and zv open and
/// close them through the editor's folding actions, as at the line a closed fold the caret stands in shows on; zm, zr, zM,
/// zR, zx and zX fold them to Vim's 'foldlevel', every region deeper than it folded and the rest unfolded, as the editor's
/// Expand All to Level does; and zj, zk, [z and ]z move over them. j and k aim on at the column they aimed at before.</summary>
public sealed partial class Vim
{
    /// <summary>The keys after z that open or close folds.</summary>
    private static readonly HashSet<string> FoldCommands = ["o", "O", "c", "C", "a", "A", "v", "R", "M", "m", "r", "x", "X"];

    /// <summary>Vim's 'foldlevel': the depth of folds left open, those deeper folded; null until a z command first reads
    /// it from the folds as they stand (<see cref="LevelOf"/>), as the editor opened them.</summary>
    private int? foldLevel;

    /// <summary>The keys after z that move over folds.</summary>
    private static readonly HashSet<string> FoldMotions = ["j", "k"];

    /// <summary>A z command that opens or closes folds, j and k aiming on at <paramref name="aimed"/> where they aimed
    /// before, else at the carets' own columns.</summary>
    private VimResult Folding(Command command, TextSnapshot text, SelectionSet selections, IVimView view, int[]? aimed)
    {
        int n = Math.Max(command.Count, 1);
        int tab = view.Indent.TabWidth;
        int[] aims = aimed ?? [.. selections.Items.Select(s => AimFrom(text, s.Caret, tab))];
        int line = text.GetLineFromOffset(Math.Min(selections.Primary.Caret, text.Length));
        bool closed = Shown(line) is var (first, last) && last > first;
        IReadOnlyList<(int First, int Last, bool Closed, int Depth)> folds = view.Folds(text);
        int deepest = folds.Count == 0 ? 0 : folds.Max(f => f.Depth);
        foldLevel ??= folds.Count == 0 ? null : LevelOf(folds);
        int level = foldLevel ?? 0;
        switch (command.Name)
        {
            case "zo":
                Repeat(EditorActions.Unfold, n);
                break;
            case "zc":
                Repeat(EditorActions.Fold, n);
                break;
            case "za":
                // On a closed fold, as many closed folds opened as the count asks; on an open one, as many closed.
                Repeat(closed ? EditorActions.Unfold : EditorActions.Fold, n);
                break;
            case "zO" or "zA" when closed:
                // A closed fold opened with every fold it holds.
                view.RunFolding(text, Shown(line).First, EditorActions.UnfoldRecursively);
                break;
            case "zC" or "zA":
                // Every fold holding the line closed, the innermost first.
                Repeat(EditorActions.Fold, int.MaxValue);
                break;
            case "zv":
                view.OpenFold(text, line);
                break;
            case "zR":
                foldLevel = deepest;
                view.RunFolding(text, line, EditorActions.UnfoldAll);
                break;
            case "zM":
                foldLevel = 0;
                view.RunFolding(text, line, EditorActions.FoldAll);
                break;
            case "zm":
                // Folded to a level less, even where it was 0 already.
                foldLevel = (int)Math.Max(0, level - (long)n);
                view.FoldToLevel(text, foldLevel.Value);
                break;
            case "zr" when level < deepest:
                // A level more, never past the deepest fold's; at that already nothing is folded or unfolded.
                foldLevel = (int)Math.Min(deepest, level + (long)n);
                view.FoldToLevel(text, foldLevel.Value);
                break;
            case "zx" or "zX":
                // Folded to the level again, the folds opened and closed by hand since undone; zx then shows the caret's line.
                view.FoldToLevel(text, level);
                if (command.Name == "zx")
                {
                    view.OpenFold(text, line);
                }
                break;
        }
        folded = view.Folded(text);
        return Aimed(selections, aims);

        void Repeat(string action, int times)
        {
            for (int i = 0; i < times; i++)
            {
                IReadOnlyList<(int First, int Last, bool Closed, int Depth)> before = view.Folds(text);
                view.RunFolding(text, Shown(line).First, action);
                folded = view.Folded(text);
                if (view.Folds(text).SequenceEqual(before))
                {
                    break;
                }
            }
        }
    }

    /// <summary>The level folds stand at: one less than the depth of the shallowest closed one, else the deepest's.</summary>
    private static int LevelOf(IReadOnlyList<(int First, int Last, bool Closed, int Depth)> folds) =>
        folds.Any(f => f.Closed) ? folds.Where(f => f.Closed).Min(f => f.Depth) - 1 : folds.Max(f => f.Depth);

    /// <summary>zj and zk: the line <paramref name="n"/> folds on, to the next fold's first line down or the last line of
    /// the one before up, a closed fold counted as one; as far as there are folds, null where there is none.</summary>
    private int? FoldStep(TextSnapshot text, int caret, int n, bool down, IVimView view)
    {
        IReadOnlyList<(int First, int Last, bool Closed, int Depth)> folds = view.Folds(text);
        int at = text.GetLineFromOffset(Math.Min(caret, text.Length));
        int? reached = null;
        for (int i = 0; i < n; i++)
        {
            int? next = null;
            foreach ((int first, int last, bool _, int _) in folds)
            {
                // A fold a closed one holds is none of its own.
                if (Shown(first).First != first)
                {
                    continue;
                }
                if (down && first > at && (next is null || first < next))
                {
                    next = first;
                }
                else if (!down && last < Shown(at).First && (next is null || last > next))
                {
                    next = last;
                }
            }
            if (next is not { } to)
            {
                break;
            }
            (at, reached) = (to, to);
        }
        return reached;
    }

    /// <summary>[z and ]z: the first line (last for ]z) of the innermost open fold holding the caret's line, or where it
    /// stands there already of the open fold holding that one, <paramref name="n"/> times over; as far as there are
    /// folds, null where there is none.</summary>
    private int? FoldEdge(TextSnapshot text, int caret, int n, bool end, IVimView view)
    {
        IReadOnlyList<(int First, int Last, bool Closed, int Depth)> open = [.. view.Folds(text).Where(f => !f.Closed && Shown(f.First).First == f.First)];
        int at = text.GetLineFromOffset(Math.Min(caret, text.Length));
        int? reached = null;
        for (int i = 0; i < n; i++)
        {
            int line = at;
            (int First, int Last)? edge = null;
            foreach ((int first, int last, bool _, int _) in open)
            {
                bool holds = first <= line && line <= last && (end ? last > line : first < line);
                if (holds && (edge is not { } inner || last - first < inner.Last - inner.First))
                {
                    edge = (first, last);
                }
            }
            if (edge is not { } found)
            {
                break;
            }
            at = end ? found.Last : found.First;
            reached = at;
        }
        return reached;
    }
}
