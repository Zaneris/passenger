using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

public sealed partial class CodeEditor
{
    private static readonly SemaphoreSlim GuideWorkers = new(2);
    private string? guideLanguage;
    private GuideStyle guideStyle = GuideStyle.Plain;
    private int defaultColumn;
    private int? fileColumn;
    private Painted? guideLayer;
    private Painted? activeLayer;
    private (int Part, int Block) highlighted = (-1, -1);
    private GuidePage shownGuides = new();
    private GuidePage spareGuides = new();
    private bool readingGuides;

    public void SetGuideSource(string language, string? maxLineLength)
    {
        guideLanguage = CodeBlocks.Supports(language) ? language : null;
        if (guideLanguage is not null && guideLayer is null)
        {
            guideLayer = new Painted(context => DrawGuides(context, false));
            activeLayer = new Painted(context => DrawGuides(context, true));
            VisualChildren.Insert(1, guideLayer);
            VisualChildren.Insert(2, activeLayer);
        }
        fileColumn = string.Equals(maxLineLength, "off", StringComparison.OrdinalIgnoreCase) ? 0 : EditorConfig.Number(maxLineLength);
        RefreshGuides();
    }

    /// <summary>A negative column disables even a ruler named by the file.</summary>
    public void SetGuides(GuideStyle style, int column)
    {
        guideStyle = style;
        defaultColumn = column;
        RefreshGuides();
    }

    /// <summary>Two buffers per view. Only the worker touches the spare's blocks. Scroll through a margin
    /// either side before requesting more. A collapsed stretch splits the request so its contents cost no scan.</summary>
    private sealed class GuidePage
    {
        public TextSnapshot? Text;
        public IReadOnlyList<FoldRegion>? Folds;
        public string Language = "";
        public int Tab;
        public readonly List<(int First, int Last, CodeBlocks Blocks)> Parts = [];
        public int Count;

        public void Include(int first, int last)
        {
            if (Count == Parts.Count)
            {
                Parts.Add((first, last, new()));
            }
            else
            {
                Parts[Count] = (first, last, Parts[Count].Blocks);
            }
            Count++;
        }

        public void Read()
        {
            for (int i = 0; i < Count; i++)
            {
                (int First, int Last, CodeBlocks Blocks) part = Parts[i];
                part.Blocks.Read(Text!, Folds!, Language, part.First, part.Last, Tab);
            }
        }

        public CodeBlocks? At(int line)
        {
            for (int i = 0; i < Count; i++)
            {
                if (Parts[i].First <= line && line <= Parts[i].Last)
                {
                    return Parts[i].Blocks;
                }
            }
            return null;
        }

        public bool Covers(List<RowSpan> rows)
        {
            int part = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                while (part < Count && Parts[part].Last < rows[i].Line)
                {
                    part++;
                }
                if (part == Count || Parts[part].First > rows[i].Line)
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>Extending a name inside a line leaves the opening lines and the whitespace before them
    /// unchanged. Keep both retained drawings and the analysis. A fresh parser answer has its own fold list
    /// and will still invalidate this page.</summary>
    private void FollowGuideEdit(DocumentChangedEventArgs change)
    {
        if (shownGuides.Text != change.Before || change.Edits.Count != 1 || guideLanguage is not
            ("csharp" or "javascript" or "typescript" or "css" or "json" or "python" or "gdscript" or "proto" or "graphql"))
        {
            return;
        }
        TextEdit edit = change.Edits[0];
        if (edit.Length != 0 || edit.Text.Length != 1 || !char.IsAsciiLetterOrDigit(edit.Text[0]) ||
            edit.Start == 0 || !char.IsAsciiLetterOrDigit(change.Before[edit.Start - 1]))
        {
            return;
        }
        int line = change.Before.GetLineFromOffset(edit.Start);
        if (change.Before.GetLine(line).Length >= CodeBlocks.PrefixLength)
        {
            return;
        }
        shownGuides.Text = change.After;
        shownGuides.Folds = FoldRegions;
    }

    private void RequestGuides(TextSnapshot text, string language, int tab)
    {
        if (readingGuides)
        {
            return;
        }
        GuidePage page = spareGuides;
        page.Text = text;
        page.Language = language;
        page.Tab = tab;
        page.Folds = FoldRegions;
        page.Count = 0;
        int first = Math.Max(0, rowsShown[0].Line - 32);
        for (int i = 1; i < rowsShown.Count; i++)
        {
            if (rowsShown[i].Line > rowsShown[i - 1].Line + 1)
            {
                page.Include(first, rowsShown[i - 1].Line);
                first = rowsShown[i].Line;
            }
        }
        page.Include(first, Math.Min(text.LineCount - 1, rowsShown[^1].Line + 32));
        readingGuides = true;
        _ = BackgroundWork.Run(async () =>
        {
            await GuideWorkers.WaitAsync().ConfigureAwait(false);
            try
            {
                page.Read();
            }
            finally
            {
                GuideWorkers.Release();
                Dispatcher.UIThread.Post(FinishGuides);
            }
        });
    }

    private void FinishGuides()
    {
        readingGuides = false;
        (shownGuides, spareGuides) = (spareGuides, shownGuides);
        spareGuides.Text = null;
        spareGuides.Folds = null;
        RefreshGuides();
    }

    // Retain every ordinary guide when only the caret moved. Its stronger stroke has its own visual.
    private void RefreshGuides(bool redraw = true)
    {
        if (guideLayer is null || activeLayer is null || frameText is not { } text)
        {
            return;
        }
        if (redraw)
        {
            guideLayer.Place(new Rect(frameSize));
            activeLayer.Place(new Rect(frameSize));
            guideLayer.Redraw();
        }
        (int Part, int Block) next = (-1, -1);
        GuidePage? scopes = null;
        if (guideLanguage is { } language && (guideStyle != GuideStyle.Off || stickyLimit > 0) && rowsShown.Count > 0 && text == document.Snapshot)
        {
            int tab = Math.Max(1, Indent.TabWidth);
            GuidePage page = shownGuides;
            if (page.Text != text || page.Folds != FoldRegions || page.Language != language || page.Tab != tab || !page.Covers(rowsShown))
            {
                RequestGuides(text, language, tab);
                guideLayer.Redraw();
            }
            else
            {
                scopes = page;
                int caret = CaretPosition.Line;
                for (int p = 0; p < page.Count; p++)
                {
                    (int First, int Last, CodeBlocks Blocks) part = page.Parts[p];
                    if (caret < part.First || caret > part.Last)
                    {
                        continue;
                    }
                    IReadOnlyList<CodeBlock> blocks = part.Blocks.Blocks;
                    for (int i = blocks.Count - 1; i >= 0; i--)
                    {
                        if (blocks[i].Opening <= caret && caret <= blocks[i].Last)
                        {
                            next = (p, i);
                            break;
                        }
                    }
                }
            }
        }
        RefreshSticky(text, scopes);
        if (redraw || next != highlighted)
        {
            highlighted = next;
            activeLayer.Redraw();
        }
    }

    private void DrawGuides(DrawingContext context, bool active)
    {
        if (guideLanguage is null || (active && highlighted.Part < 0))
        {
            return;
        }
        double left = TextLeft - scroll.X;
        using DrawingContext.PushedState clip = context.PushClip(new Rect(frameGutter, 0, Math.Max(0, frameSize.Width - frameGutter), frameSize.Height));
        int column = fileColumn ?? defaultColumn;
        double ruler = left + column * metrics.CharWidth;
        if (!active && defaultColumn >= 0 && column > 0 && ruler >= frameGutter && ruler < frameSize.Width)
        {
            context.DrawLine(palette.PenOf(palette.Ruler, 1), new(ruler, 0), new(ruler, frameSize.Height));
        }
        if (guideStyle == GuideStyle.Off || rowsShown.Count == 0)
        {
            return;
        }
        GuidePage page = shownGuides;
        if (page.Text != frameText || page.Folds != FoldRegions || page.Language != guideLanguage
            || page.Tab != Math.Max(1, Indent.TabWidth) || !page.Covers(rowsShown))
        {
            return;
        }
        for (int p = 0; p < page.Count; p++)
        {
            if (active && p != highlighted.Part)
            {
                continue;
            }
            (int First, int Last, CodeBlocks Blocks) part = page.Parts[p];
            IReadOnlyList<CodeBlock> blocks = part.Blocks.Blocks;
            int limit = active ? highlighted.Block + 1 : blocks.Count;
            for (int i = active ? highlighted.Block : 0; i < limit; i++)
            {
                CodeBlock block = blocks[i];
                double x = left + block.Column * metrics.CharWidth + 0.5;
                if (x < frameGutter || x >= frameSize.Width || block.Last < rowsShown[0].Line || block.Opening >= rowsShown[^1].Line)
                {
                    continue;
                }
                IBrush brush = guideStyle == GuideStyle.Plain ? (active ? palette.ActiveIndentGuide : palette.IndentGuide)
                    : (block.Depth % 4) switch
                    {
                        0 => palette.Guide1,
                        1 => palette.Guide2,
                        2 => palette.Guide3,
                        _ => palette.Guide4,
                    };
                IPen pen = palette.PenOf(brush, active ? 2 : 1);
                double top = double.NaN;
                double bottom = 0;
                for (int row = Sorted.FirstAtOrAfter(rowsShown, static r => r.Line, Math.Max(part.First, block.Opening + 1));
                    row < rowsShown.Count && rowsShown[row].Line <= Math.Min(part.Last, block.Last); row++)
                {
                    RowSpan span = rowsShown[row];
                    double y = rowsShownAt[row] * metrics.LineHeight - scroll.Y;
                    if (span.Row == 0 ? part.Blocks.Width(span.Line) > block.Column : left + span.Indent > x)
                    {
                        if (double.IsNaN(top))
                        {
                            top = y;
                        }
                        bottom = y + metrics.LineHeight;
                    }
                    else if (!double.IsNaN(top))
                    {
                        context.DrawLine(pen, new(x, top), new(x, bottom));
                        top = double.NaN;
                    }
                }
                if (!double.IsNaN(top))
                {
                    context.DrawLine(pen, new(x, top), new(x, bottom));
                }
            }
        }
    }
}
