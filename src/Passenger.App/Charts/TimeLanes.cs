using Passenger.Core;

namespace Passenger.App.Charts;

/// <summary>A timeline's lanes on its time axis, top to bottom: each its name (its label's words, its tip, what a screen
/// reader calls it), where it stands and how tall it is, so a point finds the lane it is over. Each timeline draws its
/// lanes' marks itself.</summary>
public sealed class TimeLanes
{
    private readonly List<Lane> lanes = [];

    /// <summary>How many lanes there are.</summary>
    public int Count => lanes.Count;

    /// <summary>Where the last lane ends.</summary>
    public double Bottom { get; private set; }

    /// <summary>Takes every lane away, the next to begin at <paramref name="top"/>.</summary>
    public void Clear(double top = 0)
    {
        lanes.Clear();
        Bottom = top;
    }

    /// <summary>A lane under the last, <paramref name="gap"/> below it, named and as tall as given; its number.</summary>
    public int Add(Words name, double height, double gap = 0)
    {
        double top = lanes.Count == 0 ? Bottom : Bottom + gap;
        lanes.Add(new Lane(name, top, height));
        Bottom = top + height;
        return lanes.Count - 1;
    }

    /// <summary>Names a lane anew, as what it holds changes.</summary>
    public void Rename(int lane, Words name) => lanes[lane] = lanes[lane] with { Name = name };

    public Words NameOf(int lane) => lanes[lane].Name;

    public double TopOf(int lane) => lanes[lane].Top;

    public double HeightOf(int lane) => lanes[lane].Height;

    /// <summary>The lane at a height, or -1 for none (between lanes, or above or below them all).</summary>
    public int At(double y)
    {
        for (int i = 0; i < lanes.Count; i++)
        {
            if (y >= lanes[i].Top && y < lanes[i].Top + lanes[i].Height)
            {
                return i;
            }
        }
        return -1;
    }

    private sealed record Lane(Words Name, double Top, double Height);
}
