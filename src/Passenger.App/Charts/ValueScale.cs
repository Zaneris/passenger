using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.App.Profiling;
using Passenger.Core;

namespace Passenger.App.Charts;

/// <summary>Every chart's one value scale: the range its values are drawn across (from zero to the most, at least
/// <see cref="Least"/>, where they count from zero, else from the least to the most; a range of one value across the
/// middle), where a value stands along a stretch of the chart, a value in its unit's words (<see cref="Unit"/>), and the
/// axis saying the range: the top's value at the top, the foot's at the foot, a marked value at its line, each laid out
/// once in the muted colour and drawn again as it is, frame after frame, until its value, the language in force, the font
/// or the theme changes.</summary>
public sealed class ValueScale
{
    /// <summary>The room an axis's words keep from the plot beside them.</summary>
    public const double Apart = Gaps.Small;

    /// <summary>The colour token an axis's words and its mark's line are drawn in, which its chart reads as it draws.</summary>
    public const string Colour = TokenKeys.TextMuted;

    private readonly Label top = new();
    private readonly Label foot = new();
    private readonly Label marked = new();
    private IBrush? markBrush;
    private Pen? markPen;
    private double widest;

    /// <summary>Where the words drawn so far in this frame stand, so the next keeps clear of them.</summary>
    private readonly (double Top, double Bottom)[] taken = new (double, double)[3];
    private int placed;

    /// <summary>How a value is said: a number, a while, a size or a share, as its chart's values are.</summary>
    public Func<double, Words> Unit { get; set; } = value => Numbers.Words(value, 2);

    /// <summary>How its axis writes a bound and zero, where that is plainer than a reading's words (a share's "0%" where a
    /// reading keeps its places, "0.00%"); null for <see cref="Unit"/>.</summary>
    public Func<double, Words>? AxisUnit { get; set; }

    /// <summary>Whether the range counts from zero, else from the least value.</summary>
    public bool FromZero { get; init; }

    /// <summary>The least the range reaches up to where it counts from zero: a percentage's 1, a frame's budget twice.</summary>
    public double Least { get; set; }

    /// <summary>A value marked across the chart with its words, as a 60 Hz frame's time is; null for none.</summary>
    public double? Mark { get; set; }

    /// <summary>The range's foot, which the chart draws at its bottom (or left).</summary>
    public double Low { get; private set; }

    /// <summary>The range's top, which the chart draws at its top (or right).</summary>
    public double High { get; private set; }

    /// <summary>The least of the values fitted.</summary>
    public double Lowest { get; private set; }

    /// <summary>The most of the values fitted, which a range cut short (<see cref="Fit"/>) leaves past its top.</summary>
    public double Highest { get; private set; }

    /// <summary>Whether it holds a range: false until values are fitted, and again once cleared.</summary>
    public bool Fitted { get; private set; }

    /// <summary>Whether its range is one value, which a chart draws across its middle.</summary>
    public bool Flat => High - Low < 1e-9;

    /// <summary>The range drawn changed: its foot, its top, or whether it holds one.</summary>
    public event EventHandler? Changed;

    /// <summary>Takes the values' least and most; the range drawn is cut short at <paramref name="cut"/> where the most runs
    /// far past the rest (a first frame many times the others), never below <see cref="Least"/>.</summary>
    public void Fit(double lowest, double highest, double cut = double.PositiveInfinity)
    {
        double low = FromZero ? Math.Min(0, lowest) : lowest;
        double high = FromZero ? Math.Max(Least, Math.Min(highest, cut)) : Math.Min(highest, cut);
        Lowest = lowest;
        Highest = highest;
        if (Fitted && low == Low && high == High)
        {
            return;
        }
        (Low, High, Fitted) = (low, Math.Max(low, high), true);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Forgets how wide its words have been, so the next measure takes their width now (the language in force
    /// changed them).</summary>
    public void Remeasure() => widest = 0;

    /// <summary>Lets go of its range and of how wide its words have been.</summary>
    public void Clear()
    {
        widest = 0;
        if (Fitted)
        {
            Fitted = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Where a value stands from <paramref name="from"/> (the foot's place) to <paramref name="to"/> (the top's): a
    /// flat range's one value halfway.</summary>
    public double At(double value, double from, double to) => Flat ? (from + to) / 2 : from + ((to - from) * (value - Low) / (High - Low));

    /// <summary>A value in the unit's words.</summary>
    public Words WordsOf(double value) => Unit(value);

    /// <summary>How wide the axis's words are, in <paramref name="brush"/> (<see cref="Colour"/>'s): the widest laid out
    /// since the range was last cleared, so a column of them only widens while the values come.</summary>
    public double LabelsWidth(Control chart, IBrush brush)
    {
        if (!Fitted)
        {
            return 0;
        }
        Typeface face = Face(chart);
        widest = Math.Max(widest, top.Laid(this, High, face, brush, null).Width);
        if (!Flat)
        {
            widest = Math.Max(widest, foot.Laid(this, Low, face, brush, null).Width);
        }
        if (Mark is double mark)
        {
            widest = Math.Max(widest, marked.Laid(this, mark, face, brush, null).Width);
        }
        return Math.Ceiling(widest);
    }

    /// <summary>Draws the axis's words in the column ending at <paramref name="right"/>, each level with its place on the plot
    /// running from <paramref name="footAt"/> up to <paramref name="topAt"/> and kept inside the chart: the top's value, the
    /// mark's, then the foot's where it has room clear of the others (a flat range's one value alone). Each is cut short
    /// with an ellipsis past <paramref name="room"/> where given.</summary>
    public void DrawAxis(DrawingContext context, Control chart, IBrush brush, double right, double topAt, double footAt, double? room = null)
    {
        if (!Fitted)
        {
            return;
        }
        Typeface face = Face(chart);
        placed = 0;
        Place(context, chart, top, Flat ? (topAt + footAt) / 2 : topAt, High, face, brush, right, room);
        if (Mark is double mark && mark > Low && mark < High)
        {
            Place(context, chart, marked, At(mark, footAt, topAt), mark, face, brush, right, room);
        }
        if (!Flat)
        {
            Place(context, chart, foot, footAt, Low, face, brush, right, room);
        }
    }

    /// <summary>Draws one of the axis's words level with <paramref name="y"/>, right-aligned at <paramref name="right"/> and
    /// kept inside the chart, unless it would stand over one drawn before it.</summary>
    private void Place(DrawingContext context, Control chart, Label label, double y, double value, Typeface face, IBrush brush, double right, double? room)
    {
        TextLayout text = label.Laid(this, value, face, brush, room);
        double at = Math.Clamp(y - (text.Height / 2), 0, Math.Max(0, chart.Bounds.Height - text.Height));
        for (int i = 0; i < placed; i++)
        {
            if (at < taken[i].Bottom && at + text.Height > taken[i].Top)
            {
                return;
            }
        }
        taken[placed++] = (at, at + text.Height);
        label.Draw(context, brush, new Point(right - text.Width, at));
    }

    /// <summary>Draws the mark's line across the plot from <paramref name="left"/> to <paramref name="right"/>, dashed in the
    /// muted colour, where the range reaches it.</summary>
    public void DrawMark(DrawingContext context, IBrush brush, double left, double right, double topAt, double footAt)
    {
        if (!Fitted || Mark is not double mark || mark <= Low || mark >= High)
        {
            return;
        }
        if (!ReferenceEquals(brush, markBrush))
        {
            markBrush = brush;
            markPen = new Pen(brush, 0.5, new DashStyle([3, 3], 0));
        }
        double y = At(mark, footAt, topAt);
        context.DrawLine(markPen!, new Point(left, y), new Point(right, y));
    }

    /// <summary>The face an axis's words take on a chart: the chart's font, at the caption's size.</summary>
    private static Typeface Face(Control chart) => new(TextElement.GetFontFamily(chart));

    /// <summary>One of the axis's words, laid out for the value, language, face, colour and room it was last asked for, its
    /// glyphs as one run where they can be (<see cref="Labels.Run"/>), so a frame draws it as it is.</summary>
    private sealed class Label
    {
        private double value = double.NaN;
        private UiLanguage? language;
        private Typeface face;
        private IBrush? brush;
        private double? room;
        private TextLayout? text;
        private GlyphRun? run;

        public TextLayout Laid(ValueScale scale, double asked, Typeface inFace, IBrush inBrush, double? inRoom)
        {
            if (text is not null && asked.Equals(value) && ReferenceEquals(language, UiLanguage.InForce) && face.Equals(inFace) && ReferenceEquals(brush, inBrush) && room == inRoom)
            {
                return text;
            }
            run?.Dispose();
            text?.Dispose();
            (value, language, face, brush, room) = (asked, UiLanguage.InForce, inFace, inBrush, inRoom);
            text = Labels.Of((scale.AxisUnit ?? scale.Unit)(asked).Shown, inFace, TypeRamp.Caption, inBrush, inRoom);
            run = Labels.Run(text);
            return text;
        }

        public void Draw(DrawingContext context, IBrush colour, Point at)
        {
            if (run is not null)
            {
                using (context.PushTransform(Matrix.CreateTranslation(at.X, at.Y)))
                {
                    context.DrawGlyphRun(colour, run);
                }
            }
            else
            {
                text?.Draw(context, at);
            }
        }
    }
}
