using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>A line of code as a row shows it with places in it bold (a search's matches, a usage), every list's one way:
/// its white space at either end left out, from its start where its first place stands in sight so, else cut around that
/// place to the room its row gives it, as its characters are drawn (<see cref="TextCuts.Within"/>), each end cut marked
/// "…", in the code's font. It asks its row for the whole line's room however it is cut, so it is fitted afresh at every
/// width, wider too. Its runs are kept from one line to the next as a reused row shows another, one more made only for a
/// line of more places.</summary>
public sealed class MarkedCode
{
    /// <summary>The most characters of a line a row holds.</summary>
    public const int Longest = 200;

    /// <summary>How many characters before its first place a line cut around it keeps, so the place stands in sight in a
    /// narrow row with some of what leads to it.</summary>
    public const int Before = 24;

    private readonly List<Avalonia.Controls.Documents.Run> runs = [];
    private readonly Fitting words;
    private int used;
    private string line = string.Empty;
    private IReadOnlyList<TextRange> places = [];

    /// <summary>The line as the row holds it, at most <see cref="Longest"/> characters of it.</summary>
    private LineCut held = new(string.Empty, 0, 0, 0);

    /// <summary>What the words show of the line held.</summary>
    private LineCut shown = new(string.Empty, 0, 0, 0);

    /// <param name="ligatures">Whether its code is drawn with the font's ligatures, as Settings' Enable ligatures has the
    /// editor draw it; off, as the editor draws code by default.</param>
    public MarkedCode(bool ligatures = false)
    {
        words = new Fitting(this)
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { StyleClasses.Code },
            FontFeatures = CSharp.Fonts.Features(ligatures),
            Inlines = [],
        };
    }

    /// <summary>The words the row shows the line in.</summary>
    public TextBlock Words => words;

    /// <summary>The line held, whole.</summary>
    private LineCut Whole => new(held.Text, 0, 0, held.Text.Length);

    /// <summary>A line cut to the characters a row holds, around its first place (a column from 0).</summary>
    public static LineCut Cut(string line, int at) => TextCuts.Around(line, at, Longest, Before);

    /// <summary>Shows a line with each of its places (columns of the line, in its order) bold, those the cut leaves out
    /// unshown.</summary>
    public void Show(string line, IReadOnlyList<TextRange> places)
    {
        if (line == this.line && places.SequenceEqual(this.places))
        {
            return;
        }
        this.line = line;
        this.places = places;
        // From its start where its first place is among the characters a row holds from there; the room it gets cuts it on.
        int start = line.Length - line.AsSpan().TrimStart().Length;
        held = Cut(line, places.Count == 0 || places[0].End - start <= Longest ? 0 : places[0].Start);
        words.Forget();
        Lay(Whole);
    }

    /// <summary>Shows as much of the line held as a room takes, each of its characters drawn as far along as
    /// <paramref name="reach"/> says: cut at its start only where its first place stands out of sight from there, else ended
    /// by the words' own ellipsis. Whether that changed what is shown.</summary>
    private bool Fit(ReadOnlySpan<double> reach, double room, double mark)
    {
        LineCut cut = Whole;
        if (reach.Length > 0 && places.Count > 0)
        {
            LineCut within = TextCuts.Within(held.Text, held.Of(places[0].Start), held.Of(places[0].End), reach, room, mark, Before);
            cut = within.First > 0 ? within : cut;
        }
        if (cut == shown)
        {
            return false;
        }
        Lay(cut);
        return true;
    }

    private void Lay(LineCut cut)
    {
        shown = cut;
        used = 0;
        int at = 0;
        foreach (TextRange place in places)
        {
            int start = Math.Max(at, cut.Of(held.Of(place.Start)));
            int end = Math.Max(start, cut.Of(held.Of(place.End)));
            Piece(cut.Text[at..start], bold: false);
            Piece(cut.Text[start..end], bold: true);
            at = end;
        }
        Piece(cut.Text[at..], bold: false);
        // The words show the first of the runs, as many as the line uses.
        InlineCollection inlines = words.Inlines!;
        while (inlines.Count > used)
        {
            inlines.RemoveAt(inlines.Count - 1);
        }
        while (inlines.Count < used)
        {
            inlines.Add(runs[inlines.Count]);
        }
    }

    /// <summary>The line's words: they ask the whole line's room however they are cut, and are cut as they are arranged,
    /// which measures them once more where what they show changed, so each width they come to fits them afresh.</summary>
    private sealed class Fitting(MarkedCode code) : TextBlock
    {
        /// <summary>How wide the line held is drawn whole; not a number until it is measured.</summary>
        private double whole = double.NaN;

        /// <summary>How far along the line held each of its characters is drawn, its end last; read once it overflows.</summary>
        private double[] reach = [];
        private bool isReached;
        private (Typeface Face, double Size, double Width) mark;

        protected override Type StyleKeyOverride => typeof(TextBlock);

        /// <summary>Another line, or another face: what was measured is measured again.</summary>
        public void Forget()
        {
            whole = double.NaN;
            isReached = false;
            InvalidateMeasure();
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (!double.IsNaN(whole) && (change.Property == FontFamilyProperty || change.Property == FontSizeProperty || change.Property == FontStyleProperty
                || change.Property == FontWeightProperty || change.Property == FontStretchProperty || change.Property == FontFeaturesProperty || change.Property == LetterSpacingProperty))
            {
                Forget();
                code.Lay(code.Whole);
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            Size size = base.MeasureOverride(Size.Infinity);
            whole = double.IsNaN(whole) ? size.Width : whole;
            if (availableSize.Width < whole)
            {
                Reach();
            }
            return availableSize.Width < whole ? size.WithWidth(availableSize.Width) : FittingWords.Fitted(size.WithWidth(whole));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            bool overflows = finalSize.Width < whole;
            if (overflows && !isReached)
            {
                base.MeasureOverride(Size.Infinity);
                Reach();
            }
            // Half a pixel short, so no rounding has the words' own ellipsis cut what was cut to fit.
            return code.Fit(overflows ? reach.AsSpan(0, code.held.Text.Length + 1) : [], finalSize.Width - 0.5, mark.Width) ? finalSize : base.ArrangeOverride(finalSize);
        }

        /// <summary>Reads how far along the line held, laid out whole, each of its characters is drawn: where its runs read
        /// right to left, by how wide each is in turn.</summary>
        private void Reach()
        {
            if (isReached)
            {
                return;
            }
            isReached = true;
            int length = code.held.Text.Length;
            if (reach.Length <= length)
            {
                reach = new double[Math.Max(length, Longest) + 3];
            }
            TextLine line = TextLayout.TextLines[0];
            bool turns = false;
            for (int i = 0; i <= length; i++)
            {
                reach[i] = i == length ? whole : line.GetDistanceFromCharacterHit(new CharacterHit(i));
                turns |= i > 0 && reach[i] < reach[i - 1];
            }
            reach[0] = turns ? 0 : reach[0];
            for (int i = 0; turns && i < length; i++)
            {
                reach[i + 1] = reach[i] + line.GetTextBounds(i, 1).Sum(bounds => bounds.Rectangle.Width);
            }
            Typeface face = new(FontFamily, FontStyle, FontWeight, FontStretch);
            if (mark.Face != face || mark.Size != FontSize)
            {
                using TextLayout dots = new("…", face, FontSize, null, letterSpacing: LetterSpacing);
                mark = (face, FontSize, dots.WidthIncludingTrailingWhitespace);
            }
        }
    }

    private void Piece(string said, bool bold)
    {
        if (said.Length == 0)
        {
            return;
        }
        if (used == runs.Count)
        {
            runs.Add(new Avalonia.Controls.Documents.Run());
        }
        Avalonia.Controls.Documents.Run run = runs[used++];
        run.Text = said;
        if (bold)
        {
            run.FontWeight = FontWeight.Bold;
        }
        else
        {
            run.ClearValue(TextElement.FontWeightProperty);
        }
    }
}
