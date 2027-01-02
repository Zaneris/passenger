using Avalonia;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The indentation guides and the line length guide. Each row draws the guides passing it, with what it is drawn
/// from (<see cref="KeyOf"/>), so an edit draws again only the rows whose guides it moved and a scroll only the rows come
/// into view; the caret's innermost block has its stronger line on a visual of its own, drawn again only as the caret
/// leaves the block. The blocks are read for the lines on screen and a margin either side (<see cref="CodeBlocks"/>).</summary>
public sealed partial class CodeEditor
{
    /// <summary>How much of its brackets' colour a level's guide takes: quieter than the brackets, apart from the ground.</summary>
    public const double QuietGuide = 0.4;

    /// <summary>The theme's colours for the guides, which a theme may leave out: the plain guides then take the whitespace's,
    /// the caret's block the line numbers', and the line length guide the whitespace's.</summary>
    public const string IndentGuideToken = "Editor.IndentGuide";
    public const string ActiveIndentGuideToken = "Editor.ActiveIndentGuide";
    public const string RulerToken = "Editor.Ruler";

    /// <summary>The lines read beyond those on screen, so a scroll of a few rows reads nothing again.</summary>
    private const int GuideMargin = 32;

    private readonly GuidePage guides = new();
    private readonly Painted activeGuide;
    private readonly Painted rulerBelow;
    private BlockReading guideReading;
    private GuideStyle guideStyle = GuideStyle.Levels;
    private int rulerDefault;
    private int? rulerOfFile;
    private (int Part, int Block) caretBlock = (-1, -1);
    private ulong activeDrawn;
    private ulong rulerBelowDrawn;

    /// <summary>How the shown file's blocks are read, and its <c>max_line_length</c> as its .editorconfig gives it.</summary>
    public void SetGuideSource(BlockReading reading, string? maxLineLength)
    {
        int? ofFile = string.Equals(maxLineLength, "off", StringComparison.OrdinalIgnoreCase) ? 0 : EditorConfig.Number(maxLineLength);
        if (reading != guideReading || ofFile != rulerOfFile)
        {
            guideReading = reading;
            rulerOfFile = ofFile;
            Redraw();
        }
    }

    /// <summary>The guides as Settings has them: their style, and the line length guide's column where a file names none
    /// (0 none); a negative column draws none, even where a file names one.</summary>
    public void SetGuides(GuideStyle style, int column)
    {
        if (style != guideStyle || column != rulerDefault)
        {
            guideStyle = style;
            rulerDefault = column;
            Redraw();
        }
    }

    /// <summary>The column the line length guide stands at, 0 for none: drawn only in a file whose blocks are read.</summary>
    private int RulerColumn => rulerDefault < 0 || guideReading == BlockReading.None ? 0 : rulerOfFile ?? rulerDefault;

    /// <summary>The blocks of the lines shown, in parts split where a fold hides lines, so what it hides costs nothing.</summary>
    private sealed class GuidePage
    {
        public TextSnapshot? Text;
        public IReadOnlyList<FoldRegion>? Folds;
        public IBraceMatcher? Code;
        public bool Levels;
        public BlockReading Reading;
        public int Tab;
        public long Read;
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

        /// <summary>The text changed from an offset on, which every part's blocks found above their lines follow.</summary>
        public void Edited(int offset)
        {
            foreach ((int First, int Last, CodeBlocks Blocks) part in Parts)
            {
                part.Blocks.Edited(offset);
            }
        }

        /// <summary>Lets go of the text read and of the highlighter that told of it, which holds the document.</summary>
        public void Forget()
        {
            (Text, Folds, Code, Count) = (null, null, null, 0);
            foreach ((int First, int Last, CodeBlocks Blocks) part in Parts)
            {
                part.Blocks.Forget();
            }
        }

        /// <summary>The highlighter's colours moved from an offset on, and with them what it tells of the text there: the
        /// blocks are read again, those found above their lines too where it reached them.</summary>
        public void Recoloured(int offset)
        {
            Text = null;
            Edited(offset);
        }

        /// <summary>Whether the page was read of the text an editor shows, as it is folded, coloured and indented now.</summary>
        public bool IsOf(CodeEditor editor) => ReferenceEquals(Text, editor.document.Snapshot) && ReferenceEquals(Folds, editor.FoldRegions)
            && ReferenceEquals(Code, editor.highlighter as IBraceMatcher) && Reading == editor.guideReading && Tab == Math.Max(1, editor.Indent.TabWidth);

        /// <summary>Begins the page anew for the text an editor shows, with no lines yet (<see cref="Include"/>).</summary>
        public void Begin(CodeEditor editor, bool levels)
        {
            IBraceMatcher? code = editor.highlighter as IBraceMatcher;
            if (Code != code)
            {
                Edited(0);
            }
            (Text, Folds, Code, Levels, Reading, Tab) = (editor.document.Snapshot, editor.FoldRegions, code, levels, editor.guideReading, Math.Max(1, editor.Indent.TabWidth));
            Read++;
            Count = 0;
        }

        /// <summary>Reads the blocks of the lines included.</summary>
        public void ReadParts()
        {
            for (int p = 0; p < Count; p++)
            {
                (int first, int last, CodeBlocks blocks) = Parts[p];
                blocks.Read(Text!, Folds!, Reading, first, last, Tab, Code, Levels);
            }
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

        public int PartOf(int line)
        {
            for (int p = 0; p < Count; p++)
            {
                if (Parts[p].First <= line && line <= Parts[p].Last)
                {
                    return p;
                }
            }
            return -1;
        }
    }

    /// <summary>The blocks of the rows a frame shows, read again only where the text, its folds or the rows outran them.</summary>
    private void ReadGuides(TextSnapshot text, List<RowSpan> shown)
    {
        GuidePage page = guides;
        if ((guideStyle == GuideStyle.Off && stickyLimit == 0) || guideReading == BlockReading.None || shown.Count == 0)
        {
            page.Forget();
            return;
        }
        bool levels = guideStyle == GuideStyle.Levels;
        if (page.IsOf(this) && page.Levels == levels && page.Covers(shown))
        {
            return;
        }
        page.Begin(this, levels);
        int first = Math.Max(0, shown[0].Line - GuideMargin);
        for (int i = 1; i < shown.Count; i++)
        {
            if (shown[i].Line > shown[i - 1].Line + 1)
            {
                page.Include(first, shown[i - 1].Line);
                first = shown[i].Line;
            }
        }
        page.Include(first, Math.Min(text.LineCount - 1, shown[^1].Line + GuideMargin));
        page.ReadParts();
    }

    /// <summary>Whether a block's guide passes a row: below its opening line, down to its last, where the row leaves its
    /// column empty (a wrapped row where its indent does).</summary>
    private bool GuidePasses(CodeBlocks blocks, CodeBlock block, RowSpan span) =>
        block.Opening < span.Line && span.Line <= block.Last
        && (span.Row == 0 ? blocks.Width(span.Line) > block.Column : span.Indent > GuideOffset(block.Column) + 0.5);

    /// <summary>The part of the page whose guides a line's rows draw, -1 for none or with the guides off.</summary>
    private int GuidedPart(int line) => guideStyle == GuideStyle.Off ? -1 : guides.PartOf(line);

    /// <summary>The depth of the guide a line's first row draws at a column of indentation, as the frame last drawn has it;
    /// null where none passes the line there.</summary>
    public int? GuideDepthAt(int line, int column)
    {
        if (GuidedPart(line) is not (int part and >= 0))
        {
            return null;
        }
        CodeBlocks blocks = guides.Parts[part].Blocks;
        for (int i = blocks.Blocks.Count - 1; i >= 0; i--)
        {
            if (blocks.Blocks[i].Column == column && GuidePasses(blocks, blocks.Blocks[i], GuidedAbove(line)))
            {
                return blocks.Blocks[i].Depth;
            }
        }
        return null;
    }

    /// <summary>The guides a row draws, mixed into its key.</summary>
    private void AddGuides(ref RowKey key, RowSpan span)
    {
        int part = GuidedPart(span.Line);
        if (part < 0)
        {
            return;
        }
        CodeBlocks blocks = guides.Parts[part].Blocks;
        IReadOnlyList<CodeBlock> all = blocks.Blocks;
        for (int i = 0; i < all.Count; i++)
        {
            if (GuidePasses(blocks, all[i], span))
            {
                key.Add(all[i].Column);
                key.Add(all[i].Depth);
            }
        }
    }

    /// <summary>A guide's x: the middle of the pixel column its block's column begins on.</summary>
    private double GuideX(int column) => Snapped(GuideOffset(column));

    /// <summary>How far into the text a column of indentation stands: in a file indented with spaces, as wide as a space is
    /// drawn (narrower than the average character in a proportional font), else at the tabs' stops.</summary>
    private double GuideOffset(int column) => column * (Indent.UseTabs ? metrics.CharWidth : Measures().Of(" "));

    /// <summary>The line length guide's x: where that many average characters end.</summary>
    private double RulerX(int column) => Snapped(column * metrics.CharWidth);

    private double Snapped(double x) => Math.Floor(TextLeft - scroll.X + x) + 0.5;

    /// <summary>The line length guide and the quiet guides passing a row, behind its text; a row above a line takes those of
    /// the blocks around it left of where its words begin (<paramref name="before"/>).</summary>
    private void DrawGuides(DrawingContext context, RowSpan span, double before = double.MaxValue)
    {
        double height = metrics.LineHeight;
        if (RulerColumn is > 0 and int column)
        {
            double x = RulerX(column);
            context.DrawLine(palette.PenOf(palette.Ruler, 1), new Point(x, 0), new Point(x, height));
        }
        int part = GuidedPart(span.Line);
        if (part < 0)
        {
            return;
        }
        CodeBlocks blocks = guides.Parts[part].Blocks;
        IReadOnlyList<CodeBlock> all = blocks.Blocks;
        for (int i = 0; i < all.Count; i++)
        {
            CodeBlock block = all[i];
            double x = GuideX(block.Column);
            if (x < before && GuidePasses(blocks, block, span))
            {
                context.DrawLine(palette.PenOf(GuideBrush(block, active: false), 1), new Point(x, 0), new Point(x, height));
            }
        }
    }

    private IBrush GuideBrush(CodeBlock block, bool active) => guideStyle == GuideStyle.Levels ? palette.Level(block.Depth, active)
        : active ? palette.ActiveIndentGuide : palette.IndentGuide;

    /// <summary>The caret's innermost block's line and the line length guide below the text, each drawn again only where
    /// what it draws changed: a scroll, the caret leaving the block, an edit reaching it.</summary>
    private void PlaceGuides(bool stale)
    {
        (int Part, int Block) next = (-1, -1);
        int caret = CaretPosition.Line;
        if (GuidedPart(caret) is int part and >= 0)
        {
            IReadOnlyList<CodeBlock> blocks = guides.Parts[part].Blocks.Blocks;
            for (int i = blocks.Count - 1; i >= 0; i--)
            {
                if (blocks[i].Opening <= caret && caret <= blocks[i].Last)
                {
                    next = (part, i);
                    break;
                }
            }
        }
        caretBlock = next;
        RowKey active = new();
        if (next.Part >= 0 && rowsShown.Count > 0)
        {
            active.Add(guides.Read);
            active.Add(next.Part);
            active.Add(next.Block);
            active.Add(scroll.Y);
            active.Add(rowsShown[0].Start);
            active.Add(rowsShown.Count);
            active.Add(rowShape);
            active.Add(frameGutter);
        }
        if (stale || active.Value != activeDrawn)
        {
            activeDrawn = active.Value;
            activeGuide.Place(new Rect(frameSize));
            activeGuide.Redraw();
        }
        RowKey below = new();
        double bottom = rowsShownAt.Count > 0 ? ((rowsShownAt[^1] + 1) * metrics.LineHeight) - scroll.Y : 0;
        if (RulerColumn > 0 && bottom < frameSize.Height)
        {
            below.Add(bottom);
            below.Add(frameSize.Height);
        }
        if (stale || below.Value != rulerBelowDrawn)
        {
            rulerBelowDrawn = below.Value;
            rulerBelow.Place(new Rect(frameSize));
            rulerBelow.Redraw();
        }
    }

    /// <summary>The caret's innermost block's line, down the rows shown that leave its column empty.</summary>
    private void DrawActiveGuide(DrawingContext context)
    {
        if (caretBlock.Part < 0 || caretBlock.Part >= guides.Count || rowsShown.Count == 0 || frameText is null)
        {
            return;
        }
        (int First, int Last, CodeBlocks Blocks) part = guides.Parts[caretBlock.Part];
        IReadOnlyList<CodeBlock> blocks = part.Blocks.Blocks;
        if (caretBlock.Block >= blocks.Count)
        {
            return;
        }
        CodeBlock block = blocks[caretBlock.Block];
        double x = GuideX(block.Column);
        if (x < frameGutter || x >= frameSize.Width)
        {
            return;
        }
        IPen pen = palette.PenOf(GuideBrush(block, active: true), 1);
        double top = double.NaN;
        double bottom = 0;
        for (int row = Sorted.FirstAtOrAfter(rowsShown, static r => r.Line, Math.Max(part.First, block.Opening + 1));
            row < rowsShown.Count && rowsShown[row].Line <= Math.Min(part.Last, block.Last); row++)
        {
            RowSpan span = rowsShown[row];
            double y = (rowsShownAt[row] * metrics.LineHeight) - scroll.Y;
            if (GuidePasses(part.Blocks, block, span))
            {
                top = double.IsNaN(top) ? y : top;
                bottom = y + metrics.LineHeight;
            }
            else if (!double.IsNaN(top))
            {
                context.DrawLine(pen, new Point(x, top), new Point(x, bottom));
                top = double.NaN;
            }
        }
        if (!double.IsNaN(top))
        {
            context.DrawLine(pen, new Point(x, top), new Point(x, bottom));
        }
    }

    /// <summary>The line length guide where no row stands, below the text's last.</summary>
    private void DrawRulerBelow(DrawingContext context)
    {
        double top = rowsShownAt.Count > 0 ? ((rowsShownAt[^1] + 1) * metrics.LineHeight) - scroll.Y : 0;
        if (RulerColumn is > 0 and int column && top < frameSize.Height)
        {
            double x = RulerX(column);
            if (x >= frameGutter)
            {
                context.DrawLine(palette.PenOf(palette.Ruler, 1), new Point(x, Math.Max(0, top)), new Point(x, frameSize.Height));
            }
        }
    }
}
