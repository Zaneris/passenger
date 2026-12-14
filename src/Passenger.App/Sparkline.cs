using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>A small chart of the last readings of one value, or of a few read together (a vector's parts), each a line in a
/// colour token of its own, all on one scale: from zero to the highest reading (at least <see cref="Least"/>) where it counts from zero, else
/// from the lowest reading to the highest. Each reading takes one place of <see cref="Kept"/> across, filling from the left
/// edge, or with the newest at the right edge where it ends at now; past <see cref="Kept"/> the oldest goes.</summary>
public sealed class Sparkline : Control
{
    private readonly List<double[]> readings = [];
    private readonly int kept;
    private readonly bool fromZero;
    private readonly bool fromRight;
    private readonly string[] brushes;

    public Sparkline(int kept, bool fromZero, bool fromRight, params string[] brushes)
    {
        this.kept = kept;
        this.fromZero = fromZero;
        this.fromRight = fromRight;
        this.brushes = brushes;
        Tokens.Follow(this, InvalidateVisual);
    }

    /// <summary>The least its scale reaches up to where it counts from zero: 1 for a percentage, nothing for a value of any size.</summary>
    public double Least { get; init; } = 1;

    /// <summary>How wide it is where it has the room, in less as wide as the room; 0 for the width its place gives it.</summary>
    public double Wanted { get; init; }

    /// <summary>Draw a point for a lone reading, which can be the whole history of a short-lived program.</summary>
    public bool MarkSingle { get; init; }

    /// <summary>How many readings it keeps, and so how many places it has across.</summary>
    public int Kept => kept;

    /// <summary>How many readings it holds.</summary>
    public int Count => readings.Count;

    /// <summary>The colour token of each line, in the order a reading gives its values.</summary>
    public IReadOnlyList<string> Brushes => brushes;

    /// <summary>The readings it holds, the oldest first, each a value for each line.</summary>
    public IReadOnlyList<double[]> Readings => readings;

    /// <summary>Adds a reading, a value for each line.</summary>
    public void Add(params double[] values)
    {
        readings.Add(values);
        if (readings.Count > kept)
        {
            readings.RemoveAt(0);
        }
        InvalidateVisual();
    }

    public void Clear()
    {
        readings.Clear();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(Wanted, availableSize.Width), 0);

    public override void Render(DrawingContext context)
    {
        if (readings.Count == 0 || readings.Count == 1 && !MarkSingle)
        {
            return;
        }
        double low = fromZero ? 0 : double.MaxValue;
        double high = fromZero ? Least : double.MinValue;
        foreach (double[] reading in readings)
        {
            foreach (double value in reading)
            {
                low = Math.Min(low, value);
                high = Math.Max(high, value);
            }
        }
        if (high - low < 1e-9)
        {
            // A value that stood still is a level line halfway up.
            low -= 1;
            high += 1;
        }
        Rect area = new Rect(Bounds.Size).Deflate(4);
        int first = fromRight ? kept - readings.Count : 0;
        for (int line = 0; line < brushes.Length; line++)
        {
            if (Tokens.Find(this, brushes[line]) is not { } colour)
            {
                continue;
            }
            Point At(int index)
            {
                double value = line < readings[index].Length ? readings[index][line] : low;
                double x = area.Left + (area.Width * (first + index) / Math.Max(1, kept - 1));
                return new Point(x, area.Bottom - (area.Height * (value - low) / (high - low)));
            }
            if (readings.Count == 1)
            {
                context.DrawEllipse(colour, null, At(0), 2.5, 2.5);
                continue;
            }
            StreamGeometry path = new();
            using (StreamGeometryContext draw = path.Open())
            {
                draw.BeginFigure(At(0), isFilled: false);
                for (int i = 1; i < readings.Count; i++)
                {
                    draw.LineTo(At(i));
                }
                draw.EndFigure(isClosed: false);
            }
            context.DrawGeometry(null, new Pen(colour, 1.5), path);
        }
    }
}
