using Avalonia;
using Avalonia.Controls;

namespace Passenger.App.ToolWindows;

/// <summary>The chosen package's projects, a line apiece (<see cref="PackageProjectLine"/>), all laid one way: each whole
/// name with what its line holds after it, in columns, where the window has the room for the widest of them; else every
/// name in a row of its own and what its line holds in the row under it, in line with the name's words.</summary>
internal sealed class PackageProjects : StackPanel
{
    /// <summary>Styled as the StackPanel it is.</summary>
    protected override Type StyleKeyOverride => typeof(StackPanel);

    protected override Size MeasureOverride(Size availableSize)
    {
        PackageProjectLine[] lines = [.. Children.OfType<PackageProjectLine>()];
        (double Name, double Version, double Held)[] asked = [.. lines.Select(line => line.Asked())];
        if (asked.Length > 0)
        {
            double name = asked.Max(a => a.Name);
            double version = asked.Max(a => a.Version);
            double? beside = name + version + asked.Max(a => a.Held) <= availableSize.Width ? name : null;
            foreach (PackageProjectLine line in lines)
            {
                (line.NameBeside, line.VersionWide) = (beside, version);
            }
        }
        return base.MeasureOverride(availableSize);
    }
}

/// <summary>A project's line: its name, then its version and what else it holds (a mark, its buttons, its tags), beside the
/// name or under it as <see cref="PackageProjects"/> says of every line, on as many rows as they need there.</summary>
internal sealed class PackageProjectLine : Panel
{
    /// <summary>The room between a line's parts.</summary>
    private const double Apart = Gaps.Normal;

    /// <summary>Where a name's words start, past its icon: what stands under it starts there too.</summary>
    private const double Under = RowIcon.Size + Gaps.Small;

    private readonly List<(Control Part, Point At, double Width)> laid = [];

    /// <summary>The width every line gives its name with what the line holds beside it; null with that under it.</summary>
    public double? NameBeside
    {
        get;
        set => Take(ref field, value);
    }

    /// <summary>The width every line gives its version, so what follows it stands in one column.</summary>
    public double VersionWide
    {
        get;
        set => Take(ref field, value);
    }

    private void Take<T>(ref T width, T given)
    {
        if (!EqualityComparer<T>.Default.Equals(width, given))
        {
            width = given;
            InvalidateMeasure();
        }
    }

    /// <summary>The widths its name and its version take whole, and all it holds after them in one row, the room before
    /// each among it.</summary>
    public (double Name, double Version, double Held) Asked()
    {
        foreach (Control part in Children)
        {
            part.Measure(Size.Infinity);
        }
        return (Children[0].DesiredSize.Width, Children[1].DesiredSize.Width, Apart + Children.Skip(2).Sum(part => Apart + part.DesiredSize.Width));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        laid.Clear();
        _ = Asked();
        Control name = Children[0];
        double width = NameBeside ?? Math.Min(name.DesiredSize.Width, availableSize.Width);
        RoomGiven.Measure(name, width, double.PositiveInfinity);
        laid.Add((name, default, width));
        double from = NameBeside is null ? Under : width + Apart;
        double room = Math.Max(0, availableSize.Width - from);
        Control[] rest = [.. Children.Skip(1)];
        double[] widths = [VersionWide, .. rest.Skip(1).Select(p => p.DesiredSize.Width)];
        IReadOnlyList<int> starts = ToolLayout.RowStarts([.. widths.Select(w => new ToolLayout.Piece(w))], room, Apart);
        double top = NameBeside is null ? name.DesiredSize.Height + Gaps.Hair : 0;
        double bottom = name.DesiredSize.Height;
        for (int row = 0; row < starts.Count; row++)
        {
            double x = from;
            double tallest = 0;
            for (int at = starts[row]; at < (row + 1 < starts.Count ? starts[row + 1] : rest.Length); at++)
            {
                Control part = rest[at];
                double wide = Math.Min(widths[at], room);
                RoomGiven.Measure(part, wide, double.PositiveInfinity);
                laid.Add((part, new Point(x, top), wide));
                x += wide + Apart;
                tallest = Math.Max(tallest, part.DesiredSize.Height);
            }
            bottom = Math.Max(bottom, top + tallest);
            top += tallest + Gaps.Hair;
        }
        return new Size(laid.Max(l => l.At.X + l.Width), bottom);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Each row as tall as its tallest part, its parts midway down it.
        foreach (IGrouping<double, (Control Part, Point At, double Width)> row in laid.GroupBy(l => l.At.Y))
        {
            double tallest = row.Max(l => l.Part.DesiredSize.Height);
            foreach ((Control part, Point at, double width) in row)
            {
                part.Arrange(new Rect(at, new Size(width, tallest)));
            }
        }
        return finalSize;
    }
}
