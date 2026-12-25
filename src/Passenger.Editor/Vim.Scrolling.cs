using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The z commands that move the view round the cursor: zt, zz and zb bring its line to the top, the middle or the
/// foot, z with Enter, . and - the same with the cursor on the line's first non-blank, a count naming the line to go to;
/// zh, zl, zH and zL move the view sideways and zs and ze put the cursor's column at its left or right, where lines do not
/// wrap. 'scrolloff' and 'sidescrolloff' keep rows and columns in sight round the cursor, whatever moves it or the
/// view.</summary>
public sealed partial class Vim
{
    /// <summary>The keys after z that move the view.</summary>
    private static readonly HashSet<string> ViewCommands = ["t", VimKeys.Enter, "z", ".", "b", "-", "h", "l", "H", "L", "s", "e"];

    private static bool MovesView(string name) => name.Length > 1 && name[0] == 'z' && ViewCommands.Contains(name[1..]);

    private static bool MovesViewAcross(string key) => key is "h" or "l" or "H" or "L" or "s" or "e";

    private static bool ToFirstNonBlank(string key) => key is VimKeys.Enter or "." or "-";

    private static VimScreenLine PlaceOf(string key) => key switch
    {
        "t" or VimKeys.Enter => VimScreenLine.Top,
        "b" or "-" => VimScreenLine.Bottom,
        _ => VimScreenLine.Middle,
    };

    /// <summary>A z command that moves the view, from normal mode's carets, j and k aiming on at <paramref name="aimed"/>
    /// where they aimed before and the caret stays in its column.</summary>
    private VimResult Viewed(Command command, TextSnapshot text, SelectionSet selections, IVimView view, int[]? aimed)
    {
        string key = command.Name[1..];
        int tab = view.Indent.TabWidth;
        int caret = selections.Primary.Caret;
        int[] aims = aimed ?? [.. selections.Items.Select(s => AimFrom(text, s.Caret, tab))];
        if (MovesViewAcross(key))
        {
            return ScrolledAcross(text, caret, key, command.Count, view) is not { } column ? Aimed(selections, aims)
                : Aimed(SelectionSet.Single(AtColumn(text, text.GetLineFromOffset(caret), column, tab, breakEnds)), [column]);
        }
        int from = Shown(text.GetLineFromOffset(caret)).First;
        int line = Shown(NamedLine(text, command.Count, from)).First;
        SelectionSet moved = selections;
        if (ToFirstNonBlank(key))
        {
            moved = line == from ? selections.With(s => Selection.At(FirstNonBlankOn(text, text.GetLineFromOffset(s.Caret)))) : SelectionSet.Single(FirstNonBlankOn(text, line));
            aims = [.. moved.Items.Select(s => AimFrom(text, s.Caret, tab))];
        }
        else if (line != from)
        {
            aims = [aims[selections.PrimaryIndex]];
            moved = SelectionSet.Single(KeptColumn(text, line, aims[0], tab));
        }
        view.Place(text, moved.Primary.Caret, PlaceOf(key));
        VimResult result = Aimed(moved, aims);
        if (line != from)
        {
            SetJumpMark(caret, text, view);
            result = result with { JumpedFrom = caret };
        }
        return result;
    }

    /// <summary>A z command that moves the view in visual mode, the cursor that goes to another line or column carrying its
    /// stretch there.</summary>
    private VimResult ViewedVisual(Command command, string key, TextSnapshot text, IVimView view)
    {
        int cursor = regions[visualPrimary].Cursor;
        if (MovesViewAcross(key))
        {
            return ScrolledAcross(text, cursor, key, command.Count, view) is not { } column ? ShowVisual(text, view)
                : MoveVisual(command with { Name = "|", Count = column + 1 }, text, view);
        }
        if (command.Count > 0)
        {
            MoveVisual(command with { Name = "G" }, text, view);
        }
        if (ToFirstNonBlank(key))
        {
            MoveVisual(command with { Name = "^", Count = 0 }, text, view);
        }
        view.Place(text, regions[visualPrimary].Cursor, PlaceOf(key));
        return ShowVisual(text, view);
    }

    private int FirstNonBlankOn(TextSnapshot text, int line) => VimMotions.FirstNonBlank(text, Shown(line).First, breakEnds);

    /// <summary>The line a count names, from zero, the last for one past it; the caret's own without one.</summary>
    private int NamedLine(TextSnapshot text, int count, int caretLine) => count > 0 ? Math.Min(count - 1, VimMotions.LastLine(text, breakEnds)) : caretLine;

    /// <summary>The view moved sideways as zh, zl, zH, zL, zs or ze asks, no further right than leaves the caret's line in
    /// sight; the column the caret goes to where its own is then out of sight, null where it stays or lines wrap.</summary>
    private int? ScrolledAcross(TextSnapshot text, int caret, string key, int count, IVimView view)
    {
        int shown = view.ColumnsShown;
        if (shown <= 0)
        {
            return null;
        }
        int tab = view.Indent.TabWidth;
        LineSpan line = VimMotions.LineOf(text, caret);
        int column = TextNavigation.VisualColumn(text, caret, tab);
        int last = TextNavigation.VisualColumn(text, Settled(text, line.End, breakEnds), tab);
        int kept = Math.Min(Options.SideScrollOff, (shown - 1) / 2);
        long by = Math.Max(1, count) * (long)(key is "H" or "L" ? Math.Max(1, shown / 2) : 1);
        long left = view.LeftColumn;
        left = key switch
        {
            "s" => column - kept,
            "e" => column - shown + 1 + kept,
            "l" or "L" => Math.Max(left, Math.Min(left + by, last - kept)),
            _ => left - by,
        };
        view.LeftColumn = (int)Math.Max(0, left);
        int at = view.LeftColumn;
        int least = at == 0 ? 0 : at + kept;
        int most = Math.Max(least, at + shown - 1 - kept);
        return column < least ? least : column > most ? most : null;
    }

    /// <summary>H, M and L's line, and where CTRL-E, CTRL-Y, CTRL-F and CTRL-B leave the caret: a line shown, counted as
    /// <paramref name="count"/> asks from the first (the last) that 'scrolloff' lets the caret stand on, which is the text's
    /// own first or last where that is in sight.</summary>
    private int LineKept(TextSnapshot text, VimScreenLine at, int count, IVimView view)
    {
        int inSight = view.RowsInSight(text);
        int kept = at switch
        {
            VimScreenLine.Top when view.LineShown(text, at, 1) > 0 => Math.Min(Options.ScrollOff, (inSight - 1) / 2),
            VimScreenLine.Bottom when view.LineShown(text, at, 1) < VimMotions.LastLine(text, breakEnds) => Math.Min(Options.ScrollOff, inSight / 2),
            _ => 0,
        };
        return view.LineShown(text, at, Math.Max(count, kept + 1));
    }
}
