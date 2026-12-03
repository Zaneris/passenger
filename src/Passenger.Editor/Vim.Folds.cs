using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The z commands over the folds the view holds (the editor's own regions): zo, zO, zc, zC, za, zA, zv, zR and
/// zM open and close them through the editor's folding actions, as at the line a closed fold the caret stands in shows
/// on, and zj, zk, [z and ]z move over them. j and k aim on at the column they aimed at before.</summary>
public sealed partial class Vim
{
    /// <summary>The keys after z that open or close folds.</summary>
    private static readonly HashSet<string> FoldCommands = ["o", "O", "c", "C", "a", "A", "v", "R", "M"];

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
                view.RunFolding(text, line, EditorActions.UnfoldAll);
                break;
            case "zM":
                view.RunFolding(text, line, EditorActions.FoldAll);
                break;
        }
        folded = view.Folded(text);
        return Aimed(selections, aims);

        void Repeat(string action, int times)
        {
            for (int i = 0; i < times; i++)
            {
                IReadOnlyList<(int First, int Last, bool Closed)> before = view.Folds(text);
                view.RunFolding(text, Shown(line).First, action);
                folded = view.Folded(text);
                if (view.Folds(text).SequenceEqual(before))
                {
                    break;
                }
            }
        }
    }

    /// <summary>zj and zk: the line <paramref name="n"/> folds on, to the next fold's first line down or the last line of
    /// the one before up, a closed fold counted as one; as far as there are folds, null where there is none.</summary>
    private int? FoldStep(TextSnapshot text, int caret, int n, bool down, IVimView view)
    {
        IReadOnlyList<(int First, int Last, bool Closed)> folds = view.Folds(text);
        int at = text.GetLineFromOffset(Math.Min(caret, text.Length));
        int? reached = null;
        for (int i = 0; i < n; i++)
        {
            int? next = null;
            foreach ((int first, int last, bool _) in folds)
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
        IReadOnlyList<(int First, int Last, bool Closed)> open = [.. view.Folds(text).Where(f => !f.Closed && Shown(f.First).First == f.First)];
        int at = text.GetLineFromOffset(Math.Min(caret, text.Length));
        int? reached = null;
        for (int i = 0; i < n; i++)
        {
            int line = at;
            (int First, int Last)? edge = null;
            foreach ((int first, int last, bool _) in open)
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
