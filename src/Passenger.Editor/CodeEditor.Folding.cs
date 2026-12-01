using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Code folding: the host names the regions that fold (a member's body, a type's, the usings), a folded one
/// hides the lines after its first and shows its placeholder at that line's end, and the gutter's last column has its
/// chevrons. Everything that turns a line into a height goes through rows (<see cref="Rows"/>): the lines left showing,
/// looked up in <see cref="FoldLines"/>, made once for each text and set of regions, each one row or as many as soft
/// wrap makes it. A caret that lands in folded lines unfolds them, but for the place after a placeholder (the end of the
/// last line it hides), where a click past it, End and the arrows put the caret; the pointer resting on a placeholder
/// shows the lines it hides on a card (<see cref="FoldPreviewText"/>).</summary>
public sealed partial class CodeEditor
{
    /// <summary>The gutter's folding column, at its right edge against the code.</summary>
    private const double FoldWidth = 12;

    private FoldLines? foldLines;
    private bool overGutter;

    /// <summary>The regions that fold, in offset order, each saying whether it is folded: the decorations', which every
    /// editor of the document folds alike.</summary>
    public IReadOnlyList<FoldRegion> FoldRegions => decorations.FoldRegions;

    /// <summary>A region was folded or unfolded here (a chevron, a placeholder, a key, a caret landing in one): the
    /// regions as they now stand, for the host to keep.</summary>
    public event EventHandler<IReadOnlyList<FoldRegion>>? FoldsToggled;

    public void SetFoldRegions(IReadOnlyList<FoldRegion> regions) => decorations.SetFoldRegions(regions);

    /// <summary>Whether this editor itself is setting which regions fold (a key, a chevron, a caret landing in one, a line
    /// moved): the view keeps its height then, where regions set from outside keep its place (<see cref="KeepPlace"/>).</summary>
    private bool foldingHere;

    /// <summary>Sets the regions as this editor's own act, the place a GoTo put the caret on no longer kept.</summary>
    private void SetOwnFolds(IReadOnlyList<FoldRegion> regions)
    {
        placed = null;
        foldingHere = true;
        try
        {
            decorations.SetFoldRegions(regions);
        }
        finally
        {
            foldingHere = false;
        }
    }

    /// <summary>The regions in lines for the text as it stands.</summary>
    private FoldLines Folding
    {
        get
        {
            TextSnapshot text = document.Snapshot;
            if (foldLines is not { } known || !ReferenceEquals(known.Text, text) || !ReferenceEquals(known.Folds, FoldRegions))
            {
                foldLines = known = new FoldLines(text, FoldRegions);
            }
            return known;
        }
    }

    /// <summary>The folded region whose placeholder ends a line, if any.</summary>
    private FoldRegion? FoldedAt(int line) => Folding.Placeholders.TryGetValue(line, out int index) ? FoldRegions[index] : null;

    /// <summary>The place after a shown line's placeholder: the end of the last line the fold hides, where the next line
    /// shown begins; null for a line no placeholder ends.</summary>
    private int? AfterFold(TextSnapshot text, int line)
    {
        FoldLines map = Folding;
        if (!map.Placeholders.ContainsKey(line))
        {
            return null;
        }
        int k = map.RangeAtOrBefore(line + 1);
        return k >= 0 && map.Hidden[k].First == line + 1 ? text.GetLine(map.Hidden[k].Last).End : null;
    }

    /// <summary>The line whose placeholder an offset is the place after (<see cref="AfterFold"/>), else null.</summary>
    private int? FoldBefore(TextSnapshot text, int offset)
    {
        FoldLines map = Folding;
        if (map.Hidden.Length == 0 || offset > text.Length)
        {
            return null;
        }
        int line = text.GetLineFromOffset(offset);
        int k = map.RangeAtOrBefore(line);
        return k >= 0 && map.Hidden[k].Last == line && text.GetLine(line).End == offset ? map.Hidden[k].First - 1 : null;
    }

    /// <summary>An offset, or for the place after a placeholder the end of the line it ends: where Home and a word start from.</summary>
    private int BeforeFold(TextSnapshot text, int offset) => FoldBefore(text, offset) is int line ? text.GetLine(line).End : offset;

    /// <summary>Where a move to the end of a line goes: past the placeholder ending it, if one does.</summary>
    private int PastFold(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(offset);
        return offset == text.GetLine(line).End && AfterFold(text, line) is int after ? after : offset;
    }

    /// <summary>Whether a selection's caret stands after a placeholder, the fold left folded: its other end is not in what
    /// the fold hides.</summary>
    private bool StandsAfterFold(TextSnapshot text, Selection selection) =>
        FoldBefore(text, selection.Caret) is int line && (selection.Anchor <= text.GetLine(line).End || selection.Anchor >= selection.Caret);

    /// <summary>A placeholder's words, formatted as its chip draws them.</summary>
    private TextLine PlaceholderLabel(FoldRegion region) => labels.TryGet((region.Placeholder, -8), out TextLine? label)
        ? label
        : labels.Add((region.Placeholder, -8), Format(region.Placeholder, [], RunWith(palette.Annotation)));

    /// <summary>Where a row's placeholder chip begins, from the text's left edge: a character's width past its code and hints.</summary>
    private double ChipLeft(RowSpan span, LineView view) => span.Indent + view.CodeWidth + HintsWidth(GapsOn(span)) + metrics.CharWidth;

    /// <summary>How wide a placeholder's chip is: its words and half a character's room either side.</summary>
    private double ChipWidth(FoldRegion region) => PlaceholderLabel(region).WidthIncludingTrailingWhitespace + metrics.CharWidth;

    /// <summary>Where the place after a line's placeholder is drawn: the line's last row, half a character past the chip.</summary>
    private (int Row, double X) PastPlaceholder(TextSnapshot text, int line, FoldRegion region)
    {
        (RowSpan span, int row) = RowOfOffset(text, text.GetLine(line).End, beforeWrap: false);
        return (row, ChipLeft(span, ViewOf(text, span)) + ChipWidth(region) + (metrics.CharWidth / 2));
    }

    /// <summary>The innermost region holding a line: its first line through its last.</summary>
    private int RegionAround(int line, Func<FoldRegion, bool> which)
    {
        TextSnapshot text = document.Snapshot;
        int best = -1;
        for (int i = 0; i < FoldRegions.Count; i++)
        {
            FoldRegion region = FoldRegions[i];
            int first = FoldLines.StartLineOf(text, region);
            int last = FoldLines.EndLineOf(text, region);
            if (last < 0 || !which(region))
            {
                continue;
            }
            if (line >= first && line <= last && last > first && (best < 0 || region.End - region.Start < FoldRegions[best].End - FoldRegions[best].Start))
            {
                best = i;
            }
        }
        return best;
    }

    /// <summary>The folding actions; false for any other.</summary>
    private bool RunFolding(string action)
    {
        TextSnapshot text = document.Snapshot;
        int line = text.GetLineFromOffset(selections.Primary.Caret);
        switch (action)
        {
            case EditorActions.ToggleFold:
                int around = RegionAround(line, _ => true);
                if (around >= 0)
                {
                    SetFolded(i => i == around ? !FoldRegions[i].Folded : FoldRegions[i].Folded);
                }
                return true;
            case EditorActions.Fold:
                int open = RegionAround(line, r => !r.Folded);
                if (open >= 0)
                {
                    SetFolded(i => i == open || FoldRegions[i].Folded);
                }
                return true;
            case EditorActions.Unfold:
                int shut = RegionAround(line, r => r.Folded);
                if (shut >= 0)
                {
                    SetFolded(i => i != shut && FoldRegions[i].Folded);
                }
                return true;
            case EditorActions.FoldAll:
                SetFolded(_ => true);
                return true;
            case EditorActions.UnfoldAll:
                SetFolded(_ => false);
                return true;
            case EditorActions.FoldToDefinitions:
                SetFolded(i => FoldRegions[i].Folded || FoldRegions[i].Kind is FoldKind.Body or FoldKind.DocComment);
                return true;
            case EditorActions.FoldDocComments:
                SetFolded(i => FoldRegions[i].Folded || FoldRegions[i].Kind == FoldKind.DocComment);
                return true;
            case EditorActions.UnfoldDocComments:
                SetFolded(i => FoldRegions[i].Folded && FoldRegions[i].Kind != FoldKind.DocComment);
                return true;
            case EditorActions.UnfoldRecursively or EditorActions.FoldRecursively:
                int at = RegionAround(line, _ => true);
                if (at >= 0)
                {
                    bool fold = action == EditorActions.FoldRecursively;
                    SetFolded(i => Holds(FoldRegions[at], FoldRegions[i]) ? fold : FoldRegions[i].Folded);
                }
                return true;
        }
        if (Level(EditorActions.UnfoldToLevels, action) is int level)
        {
            int within = RegionAround(line, _ => true);
            if (within >= 0)
            {
                int[] depths = Depths();
                // The region at the caret is level 1, what it holds a level deeper at each step in.
                SetFolded(i => Holds(FoldRegions[within], FoldRegions[i]) ? depths[i] - depths[within] + 1 > level : FoldRegions[i].Folded);
            }
            return true;
        }
        if (Level(EditorActions.UnfoldAllToLevels, action) is int deepest)
        {
            int[] depths = Depths();
            SetFolded(i => depths[i] > deepest);
            return true;
        }
        return false;
    }

    /// <summary>The level, from 1, an Expand to Level action of a list of them opens to; null for any other action.</summary>
    private static int? Level(IReadOnlyList<string> levels, string action)
    {
        for (int i = 0; i < levels.Count; i++)
        {
            if (levels[i] == action)
            {
                return i + 1;
            }
        }
        return null;
    }

    /// <summary>Whether a region lies wholly inside another, or is it.</summary>
    private static bool Holds(FoldRegion outer, FoldRegion inner) => outer.Start <= inner.Start && inner.End <= outer.End;

    /// <summary>Each region's depth among the regions holding it, the outermost's 1: the regions run in the order they start,
    /// each holder before what it holds.</summary>
    private int[] Depths()
    {
        int[] depths = new int[FoldRegions.Count];
        List<FoldRegion> holding = [];
        for (int i = 0; i < FoldRegions.Count; i++)
        {
            FoldRegion region = FoldRegions[i];
            while (holding.Count > 0 && !Holds(holding[^1], region))
            {
                holding.RemoveAt(holding.Count - 1);
            }
            holding.Add(region);
            depths[i] = holding.Count;
        }
        return depths;
    }

    /// <summary>Sets which regions are folded, carets in newly folded lines moved to their fold's first line.</summary>
    private void SetFolded(Func<int, bool> folded)
    {
        FoldRegion[] next = [.. FoldRegions.Select((r, i) => r with { Folded = folded(i) })];
        if (next.SequenceEqual(FoldRegions))
        {
            return;
        }
        SetOwnFolds(next);
        TextSnapshot text = document.Snapshot;
        if (selections.Items.Any(s => FoldedAway(text, s)))
        {
            SetSelections(selections.With(s => FoldedAway(text, s) ? Selection.At(HeaderEnd(text, s.Caret)) : s), reveal: true);
        }
        UpdateScrollBars();
        // A caret left showing moves nothing, so the view may stand below the rows folding left (Collapse All).
        ScrollWithinRows();
        Redraw();
        FollowInputMethod();
        FoldsToggled?.Invoke(this, FoldRegions);
    }

    /// <summary>Whether a fold hides a selection's caret, one standing after its placeholder apart.</summary>
    private bool FoldedAway(TextSnapshot text, Selection selection) => IsHidden(text.GetLineFromOffset(selection.Caret)) && !StandsAfterFold(text, selection);

    /// <summary>The end of the line a folded offset's fold starts on, where a caret folded away goes.</summary>
    private int HeaderEnd(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(offset);
        FoldLines map = Folding;
        int k = map.RangeAtOrBefore(line);
        if (k >= 0 && line <= map.Hidden[k].Last)
        {
            line = map.Hidden[k].First - 1;
        }
        return text.GetLine(Math.Max(0, line)).End;
    }

    /// <summary>The regions in text an edit moved whole (the line a moved line stepped over) carried along with it, rather
    /// than collapsed where it was taken out, so a method stepped over stays folded; the rest carried through the edits as
    /// the host carries them, and the host told.</summary>
    private void FollowMoves(IReadOnlyList<FoldRegion> before, EditPlan plan)
    {
        if (plan.Moved.Count == 0 || !before.Any(r => r.Folded && MovedBy(plan.Moved, r) is not null))
        {
            return;
        }
        FoldRegion[] carried = new FoldRegion[before.Count];
        for (int i = 0; i < carried.Length; i++)
        {
            FoldRegion region = before[i];
            carried[i] = MovedBy(plan.Moved, region) is int by
                ? region with { Start = region.Start + by, End = region.End + by }
                : region with
                {
                    Start = TextEditing.MapOffset(region.Start, plan.Edits, afterInsertions: true),
                    End = TextEditing.MapOffset(region.End, plan.Edits, afterInsertions: false),
                };
        }
        SetOwnFolds(carried);
        FoldsToggled?.Invoke(this, FoldRegions);
    }

    /// <summary>How far a region moved, when it lies in text an edit moved whole.</summary>
    private static int? MovedBy(IReadOnlyList<TextMove> moves, FoldRegion region)
    {
        foreach (TextMove move in moves)
        {
            if (region.Start >= move.From && region.End <= move.From + move.Length)
            {
                return move.To - move.From;
            }
        }
        return null;
    }

    /// <summary>Unfolds whatever hides a caret, but for one standing after a placeholder.</summary>
    private void UnfoldAroundCarets(SelectionSet carets)
    {
        if (Folding.Hidden.Length == 0)
        {
            return;
        }
        TextSnapshot text = document.Snapshot;
        Unfold([.. carets.Items.Where(s => FoldedAway(text, s)).Select(s => text.GetLineFromOffset(s.Caret))]);
    }

    /// <summary>Unfolds what an edit would change the hidden lines of at a caret standing after a placeholder (text typed
    /// or deleted there), so the change shows; a line break typed there begins a line below what the fold hides, which stays
    /// folded, and a fold whose lines move whole moves folded (<see cref="FollowMoves"/>).</summary>
    private void UnfoldEditedAfter(EditPlan plan)
    {
        if (plan.Moved.Count > 0 || Folding.Hidden.Length == 0)
        {
            return;
        }
        TextSnapshot text = document.Snapshot;
        List<int>? lines = null;
        foreach (Selection s in selections.Items)
        {
            if (FoldBefore(text, s.Caret) is not int line)
            {
                continue;
            }
            if (ChangesHidden(plan.Edits, text.GetLineStart(line + 1), s.Caret))
            {
                (lines ??= []).Add(text.GetLineFromOffset(s.Caret));
            }
        }
        Unfold(lines);
    }

    /// <summary>Whether edits change the text from <paramref name="hidden"/> to <paramref name="after"/>, the place after
    /// it, but for a line break put in at that place.</summary>
    private static bool ChangesHidden(IReadOnlyList<TextEdit> edits, int hidden, int after)
    {
        foreach (TextEdit edit in edits)
        {
            bool below = edit.Start == after && edit.Length == 0 && edit.Text.Length > 0 && edit.Text[0] is '\n' or '\r';
            if (edit.Start <= after && edit.End >= hidden && !below)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Carets standing after a placeholder moved before it, for normal mode, whose caret stands on a character shown.</summary>
    private SelectionSet BeforeFolds(TextSnapshot text, SelectionSet carets)
    {
        if (Folding.Hidden.Length == 0)
        {
            return carets;
        }
        IReadOnlyList<Selection> items = carets.Items;
        Selection[]? moved = null;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].IsEmpty && FoldBefore(text, items[i].Caret) is int line)
            {
                int end = text.GetLine(line).End;
                moved ??= [.. items];
                moved[i] = new Selection(end, end, items[i].PreferredX);
            }
        }
        return moved is null ? carets : SelectionSet.Create(moved, carets.PrimaryIndex);
    }

    /// <summary>Unfolds every folded region hiding one of these lines.</summary>
    private void Unfold(List<int>? lines)
    {
        if (lines is not { Count: > 0 })
        {
            return;
        }
        TextSnapshot text = document.Snapshot;
        SetOwnFolds([.. FoldRegions.Select(r => r.Folded && FoldLines.EndLineOf(text, r) is int end and >= 0 && lines.Any(l => l > FoldLines.StartLineOf(text, r) && l <= end) ? r with { Folded = false } : r)]);
        UpdateScrollBars();
        FoldsToggled?.Invoke(this, FoldRegions);
    }

    /// <summary>A click in the folding column or on a placeholder: the fold there toggled. Whether it was one.</summary>
    private bool ClickFold(Point at)
    {
        if (PlaceholderAt(at) is { } chip && OutermostAt(chip.Line, r => r.Folded) is int shown)
        {
            SetFolded(i => i != shown && FoldRegions[i].Folded);
            return true;
        }
        if (!ShowLineNumbers || at.X < GutterWidth - FoldWidth || at.X >= GutterWidth)
        {
            return false;
        }
        // A chevron is on a line's first row.
        (int clicked, int row) = Rows.LineOfRow(RowAtY(at.Y));
        if (row == 0 && OutermostAt(clicked, _ => true) is int index)
        {
            SetFolded(i => i == index ? !FoldRegions[i].Folded : FoldRegions[i].Folded);
            return true;
        }
        return false;
    }

    /// <summary>The widest region of a kind that starts on a line and folds something, by its place in the list.</summary>
    private int? OutermostAt(int line, Func<FoldRegion, bool> which)
    {
        TextSnapshot text = document.Snapshot;
        int? best = null;
        for (int i = FirstStartingOn(text, line); i < FoldRegions.Count && FoldLines.StartLineOf(text, FoldRegions[i]) == line; i++)
        {
            FoldRegion region = FoldRegions[i];
            if (FoldLines.EndLineOf(text, region) > line && which(region) && (best is null || region.End > FoldRegions[best.Value].End))
            {
                best = i;
            }
        }
        return best;
    }

    /// <summary>The chevron of a line's fold in the folding column, on the gutter's row of the line's first row: a folded
    /// region's always, an open one's while the pointer is over the gutter.</summary>
    private void DrawFoldMarkers(DrawingContext context, int line, double gutter)
    {
        double x = gutter - FoldWidth + 2;
        FoldLines map = Folding;
        if (!overGutter && map.Placeholders.Count == 0)
        {
            return;
        }
        TextSnapshot text = document.Snapshot;
        IPen pen = palette.PenOf(palette.LineNumber, 1.2);
        for (int i = FirstStartingOn(text, line); i < FoldRegions.Count && FoldLines.StartLineOf(text, FoldRegions[i]) <= line; i++)
        {
            FoldRegion region = FoldRegions[i];
            if (FoldLines.EndLineOf(text, region) <= line || !(region.Folded || overGutter) || IsHidden(line))
            {
                continue;
            }
            bool folded = map.Placeholders.ContainsKey(line);
            double middle = TopOf(line) - gutterTop + metrics.LineHeight / 2;
            ShapeKey key = new(folded ? ShapeKind.Folded : ShapeKind.Open, 0, 0, 0, 0);
            if (!shapes.TryGet(key, out StreamGeometry? chevron))
            {
                chevron = shapes.Add(key, new StreamGeometry());
                using StreamGeometryContext path = chevron.Open();
                if (folded)
                {
                    path.BeginFigure(new Point(2, -4), false);
                    path.LineTo(new Point(6, 0));
                    path.LineTo(new Point(2, 4));
                }
                else
                {
                    path.BeginFigure(new Point(0, -2), false);
                    path.LineTo(new Point(4, 2));
                    path.LineTo(new Point(8, -2));
                }
            }
            DrawShape(context, null, pen, chevron, x, middle);
            return;
        }
    }

    /// <summary>A folded region's placeholder after its first line's code, on a chip a click unfolds: the chip.</summary>
    private Rect DrawPlaceholder(DrawingContext context, FoldRegion region, double x, double y)
    {
        x += metrics.CharWidth;
        TextLine label = PlaceholderLabel(region);
        Rect chip = new(x, y + 2, ChipWidth(region), metrics.LineHeight - 4);
        context.FillRectangle(palette.InlayHintBack, chip, 3);
        label.Draw(context, new Point(x + metrics.CharWidth / 2, y + (metrics.LineHeight - label.Height) / 2));
        return chip;
    }

    /// <summary>The placeholder drawn under a point, if any: its line and its chip.</summary>
    private (int Line, Rect Chip)? PlaceholderAt(Point at)
    {
        Point inRows = at + new Vector(0, scroll.Y);
        foreach (RowSlot slot in slots)
        {
            if (slot.Span is not null && slot.Placeholder is { } drawn && drawn.Chip.Contains(inRows))
            {
                return (drawn.Line, drawn.Chip.Translate(new Vector(0, -scroll.Y)));
            }
        }
        return null;
    }

    /// <summary>The lines the card over a placeholder shows, one to a line of text, or null while none shows: what the
    /// pointer resting on a folded region's placeholder sees of the code it hides.</summary>
    public string? FoldPreviewText => preview?.Text;

    private FoldPreview? preview;

    /// <summary>The preview of folded code: the lines a placeholder's fold hides, coloured as the editor colours them
    /// and less the indent they share, on a card under the placeholder (over it when there is more room there), as many
    /// as the editor has room for.</summary>
    private void ShowFoldPreview(int line, Rect chip)
    {
        if (preview is { } shown && shown.Line == line)
        {
            return;
        }
        HideFoldPreview();
        TextSnapshot text = document.Snapshot;
        if (FoldedAt(line) is not { } region || FoldLines.EndLineOf(text, region) is not (int end and >= 0) || end <= line)
        {
            return;
        }
        (double across, double down) = PreviewPadding;
        double below = Bounds.Height - horizontal.DesiredSize.Height - chip.Bottom - 2;
        double above = chip.Top - 2;
        int room = Math.Max(1, (int)((Math.Max(below, above) - (2 * down)) / metrics.LineHeight));
        int first = line + 1;
        int last = Math.Min(end, first + room - 1);
        int shared = int.MaxValue;
        for (int i = first; i <= last; i++)
        {
            LineSpan span = text.GetLine(i);
            int indent = 0;
            while (indent < span.Length && text[span.Start + indent] is ' ' or '\t')
            {
                indent++;
            }
            if (indent < span.Length)
            {
                shared = Math.Min(shared, indent);
            }
        }
        shared = shared == int.MaxValue ? 0 : shared;
        int from = text.GetLineStart(first);
        IReadOnlyList<SyntaxSpan> spans = Colours(text, from, text.GetLine(last).End - from);
        int index = 0;
        TextLine[] lines = new TextLine[last - first + 1];
        string[] said = new string[lines.Length];
        double widest = 0;
        for (int i = first; i <= last; i++)
        {
            LineSpan span = text.GetLine(i);
            int start = span.Start + Math.Min(shared, span.Length);
            said[i - first] = text.GetText(start, span.End - start);
            lines[i - first] = Format(said[i - first], Runs(spans, ref index, start, span.End), null);
            widest = Math.Max(widest, lines[i - first].WidthIncludingTrailingWhitespace);
        }
        double height = (lines.Length * metrics.LineHeight) + (2 * down);
        double right = Bounds.Width - vertical.DesiredSize.Width - 4;
        double width = Math.Min(widest + (2 * across), Math.Max(metrics.CharWidth * 8, right - GutterWidth));
        double x = Math.Max(GutterWidth, Math.Min(chip.Left, right - width));
        double y = below >= height || below >= above ? chip.Bottom + 2 : chip.Top - 2 - height;
        preview = new FoldPreview(line, chip, new Rect(x, y, width, height), lines, string.Join('\n', said));
        RedrawOverlay();
    }

    /// <summary>Takes the preview card away: the pointer left its placeholder, or the folds, the text or the scroll changed.</summary>
    private void HideFoldPreview()
    {
        if (preview is not { } shown)
        {
            return;
        }
        preview = null;
        foreach (TextLine line in shown.Lines)
        {
            line.Dispose();
        }
        RedrawOverlay();
    }

    /// <summary>The preview card, over everything else the editor draws.</summary>
    private void DrawFoldPreview(DrawingContext context)
    {
        if (preview is not { } shown)
        {
            return;
        }
        (double across, double down) = PreviewPadding;
        context.DrawRectangle(palette.Background, new Pen(palette.PopupBorder, 1), shown.Card.Deflate(0.5), palette.PopupRadius, palette.PopupRadius);
        using (context.PushClip(shown.Card.Deflate(1)))
        {
            for (int i = 0; i < shown.Lines.Length; i++)
            {
                TextLine line = shown.Lines[i];
                double top = shown.Card.Top + down + (i * metrics.LineHeight) + ((metrics.LineHeight - line.Height) / 2);
                line.Draw(context, new Point(shown.Card.Left + across, top));
            }
        }
    }

    /// <summary>The room the preview card leaves around its lines: a character's width either side, half that above and below.</summary>
    private (double Across, double Down) PreviewPadding => (Math.Round(metrics.CharWidth), Math.Round(metrics.CharWidth / 2));

    /// <summary>A preview card: the placeholder it is for, by its line and chip, where the card is, and its lines formatted
    /// and as text.</summary>
    private sealed record FoldPreview(int Line, Rect Chip, Rect Card, TextLine[] Lines, string Text);

    /// <summary>The first region starting on a line at or after <paramref name="line"/>, found by where they start.</summary>
    private int FirstStartingOn(TextSnapshot text, int line)
    {
        int offset = line < text.LineCount ? text.GetLineStart(line) : text.Length + 1;
        return Sorted.FirstAtOrAfter(FoldRegions, static r => r.Start, offset);
    }

    /// <summary>The folded regions of one text in its lines: the folded lines as ranges in order with the lines folded
    /// before each, and the widest folded region starting on each line, whose placeholder ends it. Made for each change
    /// to the text, so it reads only the folded regions (of a <see cref="FoldList"/>, passing over its runs with none); the
    /// others' lines are found when one is drawn or asked for.</summary>
    private sealed class FoldLines
    {
        public FoldLines(TextSnapshot text, IReadOnlyList<FoldRegion> folds)
        {
            Text = text;
            Folds = folds;
            List<(int First, int Last)> ranges = [];
            FoldList? runs = folds as FoldList;
            for (int i = runs?.NextFolded(0) ?? 0; i < folds.Count; i = runs?.NextFolded(i + 1) ?? i + 1)
            {
                FoldRegion region = folds[i];
                if (!region.Folded)
                {
                    continue;
                }
                int start = StartLineOf(text, region);
                int first = start + 1;
                int last = EndLineOf(text, region);
                // A region that hides nothing (its lines deleted, waiting for the regions found again) shows no placeholder.
                if (start == int.MaxValue || last < first)
                {
                    continue;
                }
                if (!Placeholders.TryGetValue(start, out int widest) || region.End > folds[widest].End)
                {
                    Placeholders[start] = i;
                }
                TextEditing.Join(ranges, first, last);
            }
            Hidden = [.. ranges];
            HiddenBefore = new int[Hidden.Length + 1];
            for (int k = 0; k < Hidden.Length; k++)
            {
                HiddenBefore[k + 1] = HiddenBefore[k] + Hidden[k].Last - Hidden[k].First + 1;
            }
        }

        public TextSnapshot Text { get; }

        public IReadOnlyList<FoldRegion> Folds { get; }

        public (int First, int Last)[] Hidden { get; }

        /// <summary>How many lines the ranges before each one hide; one more than the ranges, the last all of them.</summary>
        public int[] HiddenBefore { get; }

        public int HiddenCount => HiddenBefore[^1];

        public Dictionary<int, int> Placeholders { get; } = [];

        /// <summary>A region's first line; past every line for one starting past the text.</summary>
        public static int StartLineOf(TextSnapshot text, FoldRegion region) => region.Start <= text.Length ? text.GetLineFromOffset(region.Start) : int.MaxValue;

        /// <summary>A region's last line; none for one ending past the text.</summary>
        public static int EndLineOf(TextSnapshot text, FoldRegion region) => region.End <= text.Length ? text.GetLineFromOffset(region.End) : -1;

        /// <summary>Whether a fold hides a line.</summary>
        public bool IsHidden(int line)
        {
            int k = RangeAtOrBefore(line);
            return k >= 0 && line <= Hidden[k].Last;
        }

        /// <summary>The line itself, or for one a fold hides the line its fold starts on, which shows.</summary>
        public int Shown(int line)
        {
            int k = RangeAtOrBefore(line);
            return k >= 0 && line <= Hidden[k].Last ? Hidden[k].First - 1 : line;
        }

        /// <summary>The last line on a line's row: the last its fold hides, for a line a placeholder ends or one folded.</summary>
        public int LastOnRow(int line)
        {
            int k = RangeAtOrBefore(line + 1);
            return k >= 0 && line + 1 <= Hidden[k].Last ? Hidden[k].Last : line;
        }

        /// <summary>The row a line shows on among the lines left showing; a folded line is on its fold's first line's.</summary>
        public int RowOf(int line)
        {
            int k = RangeAtOrBefore(line);
            if (k < 0)
            {
                return line;
            }
            return line <= Hidden[k].Last ? Hidden[k].First - 1 - HiddenBefore[k] : line - HiddenBefore[k + 1];
        }

        /// <summary>The line a row of the lines left showing is, past the last row the lines past the end.</summary>
        public int LineOfRow(int row)
        {
            // A range comes before the row's line when its first line, less the lines folded before it, is at most the row.
            int low = Sorted.FirstAfter(Hidden.Length, this, static (lines, k) => lines.Hidden[k].First - lines.HiddenBefore[k], row);
            return row + HiddenBefore[low];
        }

        /// <summary>The last folded range starting at or before a line, or -1.</summary>
        public int RangeAtOrBefore(int line) => Sorted.FirstAfter(Hidden, static r => r.First, line) - 1;
    }
}
