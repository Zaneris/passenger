using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.App.Charts;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A small chart of the last readings of one value, or of a few read together (a vector's parts), each a line in a
/// colour token of its own, all on one scale (<see cref="ValueChart.Scale"/>): from zero to the highest reading (at least
/// <see cref="Least"/>) where it counts from zero, else from the lowest reading to the highest, its range in a column of
/// words before the lines. Each reading takes one place of <see cref="Kept"/> across, filling from the left edge, or with
/// the newest at the right edge where it ends at now; past <see cref="Kept"/> the oldest goes. Its lines are laid out
/// again only as a reading comes or its room changes, so a frame between draws what it holds.</summary>
public sealed class Sparkline : ValueChart
{
    private readonly List<double[]> readings = [];
    private readonly int kept;
    private readonly bool fromRight;
    private readonly string[] brushes;
    private readonly StreamGeometry?[] lines;
    private Rect laidIn;

    public Sparkline(int kept, bool fromZero, bool fromRight, params string[] brushes) : base(fromZero)
    {
        this.kept = kept;
        this.fromRight = fromRight;
        this.brushes = brushes;
        lines = new StreamGeometry?[brushes.Length];
        Scale.Least = 1;
    }

    /// <summary>The least its scale reaches up to where it counts from zero: 1 for a percentage, nothing for a value of any size.</summary>
    public double Least
    {
        get => Scale.Least;
        init => Scale.Least = value;
    }

    /// <summary>How a value is said, on its axis, in its tip and to a screen reader (<see cref="ValueScale.Unit"/>).</summary>
    public Func<double, Words> Unit
    {
        get => Scale.Unit;
        init => Scale.Unit = value;
    }

    /// <summary>How its axis writes a bound and zero, where plainer than a reading's words (<see cref="ValueScale.AxisUnit"/>).</summary>
    public Func<double, Words>? AxisUnit
    {
        get => Scale.AxisUnit;
        init => Scale.AxisUnit = value;
    }

    /// <summary>A reading's words, a value for each line, in its tip and as the latest; by default its one value in the
    /// unit's words, or each line's named (<see cref="Names"/>) and listed.</summary>
    public Func<double[], Words>? ReadingWords { get; init; }

    /// <summary>Each line's name, where it charts several.</summary>
    public IReadOnlyList<Words> Names { get; init; } = [];

    /// <summary>How wide it is where it has the room, in less as wide as the room; 0 for the width its place gives it.</summary>
    public double Wanted { get; init; }

    /// <summary>How many readings it keeps, and so how many places it has across.</summary>
    public int Kept => kept;

    /// <summary>How many readings it holds.</summary>
    public int Count => readings.Count;

    /// <summary>The colour token of each line, in the order a reading gives its values.</summary>
    public IReadOnlyList<string> Brushes => brushes;

    /// <summary>The readings it holds, the oldest first, each a value for each line.</summary>
    public IReadOnlyList<double[]> Readings => readings;

    public override Words? Said => readings.Count == 0 ? null
        : ChartWords.Said(Spoken(readings[^1]), Scale.WordsOf(Scale.Lowest), Scale.WordsOf(Scale.Highest));

    /// <summary>Adds a reading, a value for each line.</summary>
    public void Add(params double[] values)
    {
        readings.Add(values);
        if (readings.Count > kept)
        {
            readings.RemoveAt(0);
        }
        Refit();
    }

    public void Clear()
    {
        readings.Clear();
        Refit();
    }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(Wanted, availableSize.Width), 0);

    public override int ReadingAt(Point point)
    {
        if (readings.Count == 0 || laidIn.Width <= 0)
        {
            return -1;
        }
        // The nearest place across, none over the axis's words or where the line has no reading yet.
        int place = (int)Math.Round((point.X - laidIn.Left) / laidIn.Width * (kept - 1));
        int at = place - (fromRight ? kept - readings.Count : 0);
        return point.X >= laidIn.Left - (ValueScale.Apart / 2) && at >= 0 && at < readings.Count ? at : -1;
    }

    protected override Words? TipOf(int reading) => reading < readings.Count ? Spoken(readings[reading]) : null;

    public override void Render(DrawingContext context)
    {
        // A ground the pointer finds, so its tip names the reading under it.
        context.FillRectangle(Avalonia.Media.Brushes.Transparent, new Rect(Bounds.Size));
        if (readings.Count < 2)
        {
            return;
        }
        Rect area = new Rect(Bounds.Size).Deflate(4);
        IBrush words = AxisColour;
        double labels = AxisWidth(Scale.LabelsWidth(this, words));
        double before = labels > 0 ? labels + ValueScale.Apart : 0;
        Rect plot = new(area.Left + before, area.Top, Math.Max(1, area.Width - before), area.Height);
        Scale.DrawAxis(context, this, words, plot.Left - ValueScale.Apart, plot.Top, plot.Bottom);
        if (plot != laidIn)
        {
            laidIn = plot;
            Array.Clear(lines);
        }
        for (int line = 0; line < brushes.Length; line++)
        {
            context.DrawGeometry(null, PenOf(brushes[line], 1.5), lines[line] ??= Line(line, plot));
        }
    }

    /// <summary>A line's path through its readings across the plot.</summary>
    private StreamGeometry Line(int line, Rect plot)
    {
        int first = fromRight ? kept - readings.Count : 0;
        StreamGeometry path = new();
        using StreamGeometryContext draw = path.Open();
        for (int i = 0; i < readings.Count; i++)
        {
            double value = line < readings[i].Length ? readings[i][line] : Scale.Low;
            Point at = new(plot.Left + (plot.Width * (first + i) / (kept - 1)), Scale.At(value, plot.Bottom, plot.Top));
            if (i == 0)
            {
                draw.BeginFigure(at, isFilled: false);
            }
            else
            {
                draw.LineTo(at);
            }
        }
        draw.EndFigure(isClosed: false);
        return path;
    }

    /// <summary>The readings changed: the scale fitted to them, the lines to be laid out again, and the tip and a screen
    /// reader told.</summary>
    private void Refit()
    {
        if (readings.Count == 0)
        {
            Scale.Clear();
        }
        else
        {
            double lowest = double.MaxValue;
            double highest = double.MinValue;
            foreach (double[] reading in readings)
            {
                foreach (double value in reading)
                {
                    lowest = Math.Min(lowest, value);
                    highest = Math.Max(highest, value);
                }
            }
            Scale.Fit(lowest, highest);
        }
        Array.Clear(lines);
        InvalidateVisual();
        TipAgain();
        SaidChanged();
    }

    /// <summary>A reading in words: as its owner says it, else its one value, or each line's named and listed.</summary>
    private Words Spoken(double[] reading)
    {
        if (ReadingWords is { } said)
        {
            return said(reading);
        }
        if (reading.Length == 1)
        {
            return Scale.WordsOf(reading[0]);
        }
        Words[] parts = new Words[reading.Length];
        for (int i = 0; i < reading.Length; i++)
        {
            parts[i] = i < Names.Count ? ChartWords.Part(Names[i], Scale.WordsOf(reading[i])) : Scale.WordsOf(reading[i]);
        }
        return Plural.Listed(parts);
    }
}
